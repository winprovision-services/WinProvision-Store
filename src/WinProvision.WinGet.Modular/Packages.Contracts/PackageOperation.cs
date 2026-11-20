namespace WinProvision.Packages.Contracts;

public enum PackageOperation
{
    Search,
    Show,
    List,
    Install,
    Upgrade,
    Uninstall,
    Source,
    Hash,
    Validate,
    Settings,
    Features,
    Export,
    Import,
    Pin,
    Configure,
    Download,
    Repair,
    Help,
    Info,
    Version
}

public enum PackageResultCategory
{
    Success,
    PrivilegeInsufficient,
    Cancelled,
    AlreadyInstalled,
    NotInstalled,
    NothingApplicable,
    UnsupportedOption,
    InvalidRequest,
    AmbiguousMatch,
    PackageNotFound,
    CatalogOrSourceFailure,
    NetworkFailure,
    DownloadFailure,
    IntegrityFailure,
    ManifestFailure,
    PolicyBlocked,
    AgreementRequired,
    AuthenticationRequired,
    NoApplicableInstaller,
    NoApplicableUpgrade,
    InstallerFailure,
    RebootRequired,
    InternalFailure,
    Unknown
}

public sealed record PackageOption(string Name, string Value);

public sealed record PackageOperationRequest(
    PackageOperation Operation,
    string? Query = null,
    string? PackageId = null,
    string? Source = null,
    string? Version = null,
    IReadOnlyList<PackageOption>? Options = null);

public sealed record RawResultCode(string Domain, long Value, string? Symbol = null);

public sealed record PackageOperationResult(
    PackageResultCategory Category,
    RawResultCode? RawCode = null,
    string? Diagnostic = null,
    string? StructuredData = null,
    bool? RebootRequired = null,
    string? StandardOutput = null,
    string? StandardError = null);

public sealed record PackageProgress(
    PackageOperation Operation,
    string? Phase,
    ulong? CompletedUnits = null,
    ulong? TotalUnits = null,
    double? Percentage = null,
    string? RawMessage = null);

public sealed record OperationOptionDescriptor(string Name, bool Required, bool TakesValue, string DocumentationUri);

public sealed record PackageOperationDescriptor(
    PackageOperation Operation,
    IReadOnlyList<OperationOptionDescriptor> Options,
    string DocumentationUri,
    string DocumentationRevision);

public sealed record PackageModuleDescriptor(
    string Capability,
    IReadOnlyList<PackageOperationDescriptor> Operations);

public interface IPackageModule
{
    PackageModuleDescriptor Descriptor { get; }
    ValueTask<PackageOperationResult> ExecuteAsync(PackageOperationRequest request,
        IProgress<PackageProgress>? progress, CancellationToken cancellationToken);
}

public interface ICommandProcessPort
{
    ValueTask<ProcessCommandResult> RunAsync(IReadOnlyList<string> arguments,
        IProgress<ProcessCommandProgress>? progress, CancellationToken cancellationToken);
}

public interface IPackageApiPort
{
    ValueTask<PackageApiResult> InvokeAsync(PackageApiRequest request,
        IProgress<PackageProgress>? progress, CancellationToken cancellationToken);
}

public sealed record PackageApiRequest(
    PackageOperation Operation,
    string? Query = null,
    string? PackageId = null,
    string? Source = null,
    string? Version = null,
    IReadOnlyList<PackageOption>? Options = null);

public sealed record PackageApiResult(
    int StatusValue,
    string StatusName,
    int ExtendedErrorCode,
    string? Data = null,
    bool? RebootRequired = null,
    uint? InstallerErrorCode = null);

public sealed record ProcessCommandProgress(string? StandardOutput, string? StandardError);

public sealed record ProcessCommandResult(int ExitCode, string StandardOutput, string StandardError);
