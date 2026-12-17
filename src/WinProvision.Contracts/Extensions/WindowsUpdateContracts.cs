// Modelos adaptados de UniGetUI.Extensions.Drivers — Copyright (c) 2025 Martí Climent — MIT License.
using WinProvision.Contracts.Operations;

namespace WinProvision.Contracts.Extensions;

public enum UpdateRebootBehavior
{
    NeverReboots = 0,
    AlwaysRequiresReboot = 1,
    CanRequestReboot = 2,
}

/// <summary>Uma atualização oferecida pelo Windows Update Agent (software ou driver).</summary>
public sealed record WindowsUpdateItem
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string Description { get; init; } = "";
    public string Kb { get; init; } = "";
    public string Severity { get; init; } = "";
    public long Size { get; init; }
    public UpdateRebootBehavior RebootBehavior { get; init; }
    public string SupportUrl { get; init; } = "";
    public bool EulaAccepted { get; init; } = true;
    /// <summary>Atualização opcional (<c>IUpdate3::BrowseOnly</c>): não entra marcada.</summary>
    public bool Optional { get; init; }
    /// <summary>GUIDs das categorias do WUA (<c>IUpdate::Categories</c>).</summary>
    public IReadOnlyList<string>? Categories { get; init; }

    // Somente drivers.
    public string DriverClass { get; init; } = "";
    public string Manufacturer { get; init; } = "";
    public string? DriverDate { get; init; }
    public string? DeviceName { get; init; }
    public string? InstalledVersion { get; init; }
}

public sealed record WindowsUpdateScan(IReadOnlyList<WindowsUpdateItem> Updates, bool RebootPending);

/// <summary>Códigos <c>OperationResultCode</c> do WUA, mais os casos de busca, licença e download.</summary>
public enum WindowsUpdateResultCode
{
    NotStarted = 0,
    InProgress = 1,
    Succeeded = 2,
    SucceededWithErrors = 3,
    Failed = 4,
    Aborted = 5,
    NotFound = 100,
    RequiresLicense = 101,
    DownloadFailed = 102,
}

public sealed record WindowsUpdateItemResult
{
    public string Id { get; init; } = "";
    public WindowsUpdateResultCode ResultCode { get; init; }
    public int HResult { get; init; }
    public bool RebootRequired { get; init; }

    public bool Succeeded => ResultCode is WindowsUpdateResultCode.Succeeded or WindowsUpdateResultCode.SucceededWithErrors;
}

public sealed record WindowsUpdateInstallReport(IReadOnlyList<WindowsUpdateItemResult> Results, bool RebootRequired);

/// <summary>Extensão que lista e instala um recorte do Windows Update. Nada roda em segundo plano.</summary>
public interface IWindowsUpdateExtension
{
    Task<OperationResult<WindowsUpdateScan>> ScanAsync(CancellationToken cancellationToken = default);

    Task<OperationResult<WindowsUpdateInstallReport>> InstallAsync(IReadOnlyCollection<string> updateIds);
}

/// <summary>Atualizações de software e do sistema.</summary>
public interface ISystemUpdatesExtension : IWindowsUpdateExtension;

/// <summary>Driver de fabricante já instalado em um dispositivo.</summary>
public sealed record InstalledDriver
{
    public string InstanceId { get; init; } = "";
    public string DeviceName { get; init; } = "";
    public string DriverClass { get; init; } = "";
    public string Manufacturer { get; init; } = "";
    public string Version { get; init; } = "";
}

/// <summary>Atualizações de drivers, drivers instalados e reversão.</summary>
public interface IDriverUpdatesExtension : IWindowsUpdateExtension
{
    Task<OperationResult<IReadOnlyList<InstalledDriver>>> ListInstalledAsync(CancellationToken cancellationToken = default);

    /// <summary>Volta à versão anterior do driver; o valor indica se é preciso reiniciar.</summary>
    Task<OperationResult<bool>> RollbackAsync(string instanceId);
}
