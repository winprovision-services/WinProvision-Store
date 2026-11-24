using System.Text.Json;

namespace WinProvision.Packages.Contracts;

[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class ExhaustiveDecisionTableAttribute(Type enumType) : Attribute
{
    public Type EnumType { get; } = enumType;
}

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
    Version,
    Dscv3,
    Mcp,
    Error,
    Complete,
    Experimental,
    Font,
    Resume
}

public enum PackageSearchField { Default, Id, Name, Moniker, Command, Tag, PackageFamilyName, ProductCode }
public enum PackageMatchMode { Exact, ExactIgnoreCase, PrefixIgnoreCase, ContainsIgnoreCase }
public sealed record PackageMatchCriterion(PackageSearchField Field, PackageMatchMode Match, string Value);

public enum PackageResultCategory
{
    Success,
    PrivilegeInsufficient,
    PrivilegeContextProhibited,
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
    EngineFailure,
    InternalFailure,
    Unknown
}

public enum PackageMessageKey
{
    Success,
    PrivilegeInsufficient,
    PrivilegeContextProhibited,
    Cancelled,
    OperationResult,
    OperationUndeclared,
    ActionUnsupported,
    ActionRequired,
    PackageIdentifierUnsupported,
    PackageIdentifierDuplicated,
    QueryUnsupported,
    PositionalArgumentsMismatch,
    ActionArgumentsRequired,
    RequiredOptionMissing,
    RequiredOptionGroupMissing,
    ExclusiveOptionsConflict,
    OptionUnsupported,
    OptionDuplicated,
    BooleanOptionExpected,
    PackageIdentifierRequired,
    SearchCriteriaRequired,
    VersionOptionUnsupported,
    EngineFailure,
    PrivilegeRequirementConflict,
    ArgumentsRejectedByEngine
}

public enum PackageOperationStarted { Yes, No, Unknown }
public enum PackageCapability { Packages }

public enum PackagePrivilegeRequirement
{
    RequiresElevation,
    DoesNotRequireElevation,
    MustNotBeElevated,
    DependsOnRequest,
    Unknown,
    ElevatesSelf
}

public enum PackageOperationEffect { ReadOnly, ChangesState, Unknown }

public sealed record PackageOption(string Name, string Value);

public sealed record PackageOperationRequest(
    PackageOperation Operation,
    string? Query = null,
    string? PackageId = null,
    string? Source = null,
    string? Version = null,
    IReadOnlyList<PackageOption>? Options = null,
    string? Action = null,
    IReadOnlyList<string>? Arguments = null,
    IReadOnlyList<PackageMatchCriterion>? Selectors = null,
    IReadOnlyList<PackageMatchCriterion>? Filters = null,
    uint? ResultLimit = null,
    PackageEngineTarget? EngineTarget = null,
    JsonElement? InputData = null);

public enum RawResultDomain { Synthetic, ProcessExitCode, WinGetComStatus, HResult, InstallerExitCode }
public sealed record RawResultCode(RawResultDomain Domain, long Value, string? Symbol = null);

public enum StructuredOutputKind { None, JsonFile, JsonDirectory, JsonLines }
public sealed record StructuredJsonFile(string RelativePath, JsonElement Data);

public sealed record PackageOperationResult(
    PackageResultCategory Category,
    RawResultCode? RawCode = null,
    PackageMessageKey? DiagnosticKey = null,
    JsonElement? StructuredData = null,
    bool? RebootRequired = null,
    string? StandardOutput = null,
    string? StandardError = null,
    RawResultCode? ExtendedRawCode = null,
    IReadOnlyList<StructuredJsonFile>? StructuredFiles = null,
    PackageOperationStarted OperationStarted = PackageOperationStarted.Unknown,
    PackageEngineInformation? EngineInformation = null,
    RawResultCode? InstallerRawCode = null);

public sealed record PackageProgress(
    PackageOperation Operation,
    PackageProgressPhase Phase,
    ulong? CompletedUnits = null,
    ulong? TotalUnits = null,
    double? Percentage = null,
    string? RawMessage = null);

public enum PackageProgressPhase { Unknown, ProcessOutput, Download, Install }

public sealed record OperationOptionDescriptor(string Name, bool Required, bool TakesValue, string DocumentationUri,
    StructuredOutputKind StructuredOutput = StructuredOutputKind.None,
    Version? SinceVersion = null,
    int MaxOccurrences = 1,
    uint? NativeContractVersion = null,
    IReadOnlyList<string>? AllowedValues = null)
{
    public PackageRequestField? RequestField { get; init; }
    public uint? NativeDeclaringContractVersion { get; init; }
    public IReadOnlyList<OperationOptionDescriptor>? Members { get; init; }
}

public enum PackageRequestField { Selectors, Filters, ResultLimit }

public sealed record PackageActionDescriptor(string Name, IReadOnlyList<OperationOptionDescriptor> Options,
    IReadOnlyList<string> RequiredOptions, int PositionalArgumentCount, string DocumentationUri,
    string DocumentationRevision,
    IReadOnlyList<IReadOnlyList<string>>? RequiredOptionGroups = null,
    IReadOnlyList<IReadOnlyList<string>>? ExclusiveOptionGroups = null,
    PackageOperationEffect Effect = PackageOperationEffect.Unknown,
    PackagePrivilegeRequirement PrivilegeRequirement = PackagePrivilegeRequirement.Unknown,
    Version? SinceVersion = null);

public sealed record PackageOperationDescriptor(
    PackageOperation Operation,
    IReadOnlyList<OperationOptionDescriptor> Options,
    string DocumentationUri,
    string DocumentationRevision,
    IReadOnlyList<PackageActionDescriptor>? Actions = null,
    bool ActionRequired = false,
    string? QueryOptionName = null,
    IReadOnlyList<IReadOnlyList<string>>? ExclusiveOptionGroups = null,
    PackageOperationEffect Effect = PackageOperationEffect.Unknown,
    PackagePrivilegeRequirement PrivilegeRequirement = PackagePrivilegeRequirement.Unknown,
    Version? SinceVersion = null);

public sealed record PackageModuleDescriptor(
    PackageCapability Capability,
    IReadOnlyList<PackageOperationDescriptor> Operations)
{
    public IReadOnlyList<PackageNativeMemberDescriptor> NativeMembers { get; init; } = [];
}

public enum PackageNativeMemberKind { ReadProperty, Event, Overload }

public sealed record PackageNativeMemberDescriptor(
    string DeclaringType,
    string Signature,
    PackageNativeMemberKind Kind,
    string ValueType,
    IReadOnlyList<string> ReturnEnums,
    string DocumentationUri,
    PackageOperation? Operation = null,
    string? Action = null,
    string? ParameterOption = null);

public sealed record PackageEngineTarget(Version? Version = null, string? Channel = null);
public sealed record PackageEngineInformation(Version Version, string? Channel = null);

public interface IPackageModule
{
    PackageModuleDescriptor Descriptor { get; }
    ValueTask<PackageOperationRequirements> EvaluateRequirementsAsync(PackageOperationRequest request,
        CancellationToken cancellationToken) => ValueTask.FromResult(Descriptor.Operations
        .FirstOrDefault(operation => operation.Operation == request.Operation) is { } descriptor
            ? new PackageOperationRequirements(descriptor.Effect, descriptor.PrivilegeRequirement)
            : new PackageOperationRequirements(PackageOperationEffect.Unknown, PackagePrivilegeRequirement.Unknown));
    ValueTask<PackageOperationResult> ExecuteAsync(PackageOperationRequest request,
        IProgress<PackageProgress>? progress, CancellationToken cancellationToken);
}

public sealed record PackageOperationRequirements(PackageOperationEffect Effect,
    PackagePrivilegeRequirement PrivilegeRequirement,
    PackageResultCategory? FailureCategory = null,
    RawResultCode? RawCode = null,
    PackageInstallerDescriptor? Installer = null,
    string? PrivilegeCause = null,
    PackagePrivilegeSource PrivilegeSource = PackagePrivilegeSource.None,
    bool InstallerElevationProhibited = false);

public enum PackagePrivilegeSource { None, InstallerElevationRequirement, InstallerScope, InstalledMachineMsi, InstalledPackageScope }

public enum PackageScopeKind { Unknown, Any, User, Machine }

public sealed record PackageInstallerDescriptor(
    string? Version,
    PackageScopeKind Scope,
    PackagePrivilegeRequirement PrivilegeRequirement);

public sealed record PackageExecutionRequest(Guid CorrelationId, string RegistrationKey,
    PackageOperationRequest Operation);
public sealed record PackageExecutionProgress(Guid CorrelationId, PackageProgress Progress);
public sealed record PackageExecutionResponse(Guid CorrelationId, PackageOperationResult Result,
    int? WorkerProcessId = null, bool? WorkerTokenElevated = null,
    bool? WorkerWindowsCompatible = null, int? WorkerWindowsCompatibilityError = null);
public sealed record PackageExecutionCancellation(Guid CorrelationId);

public interface ICommandProcessPort
{
    ValueTask<ProcessCommandResult> RunAsync(IReadOnlyList<string> arguments, string? structuredOutputPath,
        StructuredOutputKind structuredOutputKind,
        IProgress<ProcessCommandProgress>? progress, CancellationToken cancellationToken, JsonElement? inputData = null);
}

public interface IPackageApiPort
{
    ValueTask<PackageOperationRequirements> EvaluateRequirementsAsync(PackageApiRequest request,
        CancellationToken cancellationToken) => ValueTask.FromResult(new PackageOperationRequirements(
            PackageOperationEffect.Unknown, PackagePrivilegeRequirement.Unknown));
    ValueTask<PackageApiResult> InvokeAsync(PackageApiRequest request,
        IProgress<PackageProgress>? progress, CancellationToken cancellationToken);
}

public sealed record PackageApiRequest(
    PackageOperation Operation,
    string? Query = null,
    string? PackageId = null,
    string? Source = null,
    string? Version = null,
    IReadOnlyList<PackageOption>? Options = null,
    IReadOnlyList<PackageMatchCriterion>? Selectors = null,
    IReadOnlyList<PackageMatchCriterion>? Filters = null,
    uint? ResultLimit = null,
    PackageEngineTarget? EngineTarget = null,
    string? Action = null,
    IReadOnlyList<string>? Arguments = null);

public sealed record PackageApiResult(
    int StatusValue,
    string StatusName,
    int ExtendedErrorCode,
    string? Data = null,
    bool? RebootRequired = null,
    uint? InstallerErrorCode = null,
    PackageResultCategory? Category = null,
    PackageApiStatusDomain StatusDomain = PackageApiStatusDomain.FindPackagesResult,
    PackageOperationStarted OperationStarted = PackageOperationStarted.Unknown,
    PackageEngineInformation? EngineInformation = null,
    RawResultDomain RawDomain = RawResultDomain.WinGetComStatus);

public enum PackageApiStatusDomain
{
    FindPackagesResult,
    ConnectResult,
    InstallResult,
    UninstallResult,
    RepairResult,
    DownloadResult,
    CheckInstalledStatusResult,
    RefreshPackageCatalog,
    AddPackageCatalog,
    RemovePackageCatalog,
    EditPackageCatalog,
    ConfigurationTestResult
}

public sealed record ProcessCommandProgress(string? StandardOutput, string? StandardError);

public sealed record ProcessCommandResult(int ExitCode, string StandardOutput, string StandardError,
    JsonElement? StructuredData = null, IReadOnlyList<StructuredJsonFile>? StructuredFiles = null);
