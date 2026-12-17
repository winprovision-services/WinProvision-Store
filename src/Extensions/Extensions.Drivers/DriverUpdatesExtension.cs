// Dados do dispositivo portados de UniGetUI.Extensions.Drivers/DriverScripts.cs — Copyright (c) 2025 Martí Climent — MIT License.
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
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

    private const string OutputMarker = "WINPROVISION-DRIVERS:";

    // Só pacotes de terceiros (oem*.inf): os que vêm no Windows não têm versão anterior.
    private const string ListScript = """
        $ErrorActionPreference = 'Stop'
        $ProgressPreference = 'SilentlyContinue'
        [Console]::OutputEncoding = [System.Text.Encoding]::UTF8
        $devices = @(Get-CimInstance Win32_PnPSignedDriver | Where-Object { $_.InfName -like 'oem*.inf' -and $_.DeviceName } | ForEach-Object {
            [ordered]@{ instanceId = [string]$_.DeviceID; deviceName = [string]$_.DeviceName; driverClass = [string]$_.DeviceClass; manufacturer = [string]$_.Manufacturer; version = [string]$_.DriverVersion }
        })
        [Console]::Out.WriteLine('WINPROVISION-DRIVERS:' + (ConvertTo-Json -InputObject ([ordered]@{ devices = $devices }) -Depth 4 -Compress))
        """;

    // DiRollbackDriver é o mesmo "Reverter Driver" do Gerenciador de Dispositivos.
    private const string RollbackBody = """
        $ErrorActionPreference = 'Stop'
        $ProgressPreference = 'SilentlyContinue'
        Add-Type -TypeDefinition @'
        using System;
        using System.Runtime.InteropServices;
        public static class WpRollback {
            [StructLayout(LayoutKind.Sequential)] struct DevInfo { public uint Size; public Guid Class; public uint Inst; public IntPtr Reserved; }
            [DllImport("setupapi.dll")] static extern IntPtr SetupDiCreateDeviceInfoList(IntPtr guid, IntPtr hwnd);
            [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupDiOpenDeviceInfo(IntPtr set, string id, IntPtr hwnd, uint flags, ref DevInfo data);
            [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
            [DllImport("newdev.dll", SetLastError = true)] static extern bool DiRollbackDriver(IntPtr set, ref DevInfo data, IntPtr hwnd, uint flags, out bool reboot);
            public static int Run(string id, out bool reboot) {
                reboot = false;
                IntPtr set = SetupDiCreateDeviceInfoList(IntPtr.Zero, IntPtr.Zero);
                try {
                    DevInfo data = new DevInfo();
                    data.Size = (uint)Marshal.SizeOf(typeof(DevInfo));
                    if (!SetupDiOpenDeviceInfo(set, id, IntPtr.Zero, 0, ref data)) return Marshal.GetLastWin32Error();
                    return DiRollbackDriver(set, ref data, IntPtr.Zero, 1, out reboot) ? 0 : Marshal.GetLastWin32Error();
                } finally { SetupDiDestroyDeviceInfoList(set); }
            }
        }
        '@
        $reboot = $false
        $code = [WpRollback]::Run($id, [ref]$reboot)
        [Console]::Out.WriteLine('WINPROVISION-DRIVERS:' + (ConvertTo-Json -InputObject ([ordered]@{ error = $code; rebootRequired = $reboot }) -Compress))
        """;

    public async Task<OperationResult<IReadOnlyList<InstalledDriver>>> ListInstalledAsync(CancellationToken cancellationToken = default)
    {
        var run = await RunAsync(PowerShellPath, Arguments(ListScript), TimeSpan.FromMinutes(2), cancellationToken)
            .ConfigureAwait(false);
        if (run.Value is not { } payload)
            return OperationResults.Fail<IReadOnlyList<InstalledDriver>>(run.ErrorCode, run.Message ?? "Falha ao listar os drivers.");

        IReadOnlyList<InstalledDriver> devices =
            [.. (payload.Devices ?? []).DistinctBy(d => (d.DeviceName, d.Version)).OrderBy(d => d.DriverClass).ThenBy(d => d.DeviceName)];
        return OperationResults.Ok(devices);
    }

    public async Task<OperationResult<bool>> RollbackAsync(string instanceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
        // O identificador vai em Base64: nada vindo de fora vira código.
        var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(instanceId));
        var script = $"$id = [System.Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('{encoded}'))\n{RollbackBody}";

        var command = await elevation.PrepareAsync(PowerShellPath, Arguments(script)).ConfigureAwait(false);
        if (command.Value is not { } elevated)
            return OperationResults.Fail<bool>(command.ErrorCode, command.Message ?? "Elevação negada.");

        var run = await RunAsync(elevated.FileName, elevated.Arguments, TimeSpan.FromMinutes(15), CancellationToken.None)
            .ConfigureAwait(false);
        if (run.Value is not { } payload)
            return OperationResults.Fail<bool>(run.ErrorCode, run.Message ?? "Falha ao reverter o driver.");

        return payload.Error switch
        {
            0 => OperationResults.Ok(payload.RebootRequired),
            259 => OperationResults.Fail<bool>(OperationErrorCode.NotSupported, "O Windows não guardou uma versão anterior deste driver."),
            5 => OperationResults.Fail<bool>(OperationErrorCode.ElevationRequired, "Acesso negado ao reverter o driver."),
            _ => OperationResults.Fail<bool>(OperationErrorCode.Unknown, $"Falha ao reverter o driver (erro {payload.Error})."),
        };
    }

    private static string PowerShellPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");

    private static string[] Arguments(string script) =>
    [
        "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass",
        "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(script)),
    ];

    private async Task<OperationResult<DriverPayload>> RunAsync(
        string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken)
    {
        try
        {
            var output = await runner.RunAsync(new ProcessRunOptions(fileName, arguments, Timeout: timeout), cancellationToken)
                .ConfigureAwait(false);
            if (output.TimedOut)
                return OperationResults.Fail<DriverPayload>(OperationErrorCode.Timeout, "O Windows não respondeu no tempo limite.");

            var line = output.StandardOutput.Split('\n').Select(text => text.Trim())
                .LastOrDefault(text => text.StartsWith(OutputMarker, StringComparison.Ordinal));
            var payload = line is null
                ? null
                : JsonSerializer.Deserialize(line[OutputMarker.Length..], DriversJsonContext.Default.DriverPayload);
            return payload is null
                ? OperationResults.Fail<DriverPayload>(OperationErrorCode.ProcessNonZeroExit, "O Windows não devolveu um resultado.", output.ExitCode)
                : OperationResults.Ok(payload);
        }
        catch (OperationCanceledException)
        {
            return OperationResults.Cancelled<DriverPayload>("Verificação cancelada.");
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or JsonException)
        {
            return OperationResults.Fail<DriverPayload>(OperationErrorCode.ProcessLaunchFailed, ex.Message);
        }
    }
}

internal sealed record DriverPayload
{
    public List<InstalledDriver>? Devices { get; init; }
    public int Error { get; init; }
    public bool RebootRequired { get; init; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(DriverPayload))]
internal sealed partial class DriversJsonContext : JsonSerializerContext;
