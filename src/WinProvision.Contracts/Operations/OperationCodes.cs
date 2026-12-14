namespace WinProvision.Contracts.Operations;

/// <summary>
/// Represents the terminal outcome of any module or provider operation.
/// </summary>
public enum OperationStatus
{
    Success = 0,
    PartialSuccess = 1,
    NeedsReboot = 2,
    RequiresElevation = 3,
    Cancelled = 4,
    Failed = 5
}

/// <summary>
/// Standardized machine-readable error codes returned by specialist modules to orchestrators.
/// </summary>
public enum OperationErrorCode
{
    None = 0,
    Unknown = 1,
    Cancelled = 2,
    InvalidArgument = 3,
    Timeout = 4,
    ElevationRequired = 5,
    SessionNotInteractive = 6,
    ProcessLaunchFailed = 7,
    ProcessNonZeroExit = 8,
    InstallerLocked = 9,
    NetworkUnavailable = 10,
    HashMismatch = 11,
    PackageNotFound = 12,
    ProviderUnavailable = 13,
    CatalogError = 14,
    RegistryError = 15,
    PurchaseRequired = 16,
    /// <summary>The provider does not offer this operation (for example Chocolatey has no source reset).</summary>
    NotSupported = 17
}
