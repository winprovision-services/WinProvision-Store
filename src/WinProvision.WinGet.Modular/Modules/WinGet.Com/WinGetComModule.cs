using WinProvision.Packages.Contracts;
using System.Text.Json;

namespace WinProvision.Modules.WinGet.Com;

public sealed class WinGetComModule(IPackageApiPort api) : IPackageModule
{
    private readonly IPackageApiPort _api = api ?? throw new ArgumentNullException(nameof(api));

    private static readonly IReadOnlyDictionary<PackageOperation, PackageOperationDescriptor> Declared =
        new Dictionary<PackageOperation, PackageOperationDescriptor>
        {
            [PackageOperation.Search] = WinGetComOperationTables.Search,
            [PackageOperation.Show] = WinGetComOperationTables.Show,
            [PackageOperation.List] = WinGetComOperationTables.List,
            [PackageOperation.Source] = WinGetComOperationTables.Source,
            [PackageOperation.Configure] = WinGetComOperationTables.Configure,
            [PackageOperation.Settings] = WinGetComOperationTables.Settings,
            [PackageOperation.Version] = WinGetComOperationTables.Version,
            [PackageOperation.Install] = WinGetComOperationTables.Install,
            [PackageOperation.Upgrade] = WinGetComOperationTables.Upgrade,
            [PackageOperation.Uninstall] = WinGetComOperationTables.Uninstall,
            [PackageOperation.Repair] = WinGetComOperationTables.Repair,
            [PackageOperation.Download] = WinGetComOperationTables.Download
        };

    public PackageModuleDescriptor Descriptor { get; } = new(PackageCapability.Packages, Declared.Values.Select(WithOptionValues).ToArray()) { NativeMembers = WinGetComNativeSurface.Members };

    private static PackageOperationDescriptor WithOptionValues(PackageOperationDescriptor descriptor)
    {
        OperationOptionDescriptor WithValues(OperationOptionDescriptor option, string? action) => option with
        {
            AllowedValues = WinGetComOptionValues.Get(descriptor.Operation, action, option.Name),
            Members = option.Members?.Select(member => WithValues(member, action)).ToArray(),
            NativeDeclaringContractVersion = WinGetComOperationTables.DeclaringContractVersion(option)
        };
        return descriptor with
        {
            Options = descriptor.Options.Select(option => WithValues(option, null)).ToArray(),
            Actions = descriptor.Actions?.Select(action => action with
            {
                Options = action.Options.Select(option => WithValues(option, action.Name)).ToArray()
            }).ToArray()
        };
    }

    public ValueTask<PackageOperationRequirements> EvaluateRequirementsAsync(PackageOperationRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        PackageOperationDescriptor? descriptor = Declared.GetValueOrDefault(request.Operation);
        if (descriptor is null)
            return ValueTask.FromResult(new PackageOperationRequirements(PackageOperationEffect.Unknown,
                PackagePrivilegeRequirement.Unknown));
        PackageActionDescriptor? action = descriptor.Actions?.FirstOrDefault(item =>
            string.Equals(item.Name, request.Action, StringComparison.OrdinalIgnoreCase));
        if (descriptor.PrivilegeRequirement != PackagePrivilegeRequirement.DependsOnRequest)
            return ValueTask.FromResult(new PackageOperationRequirements(action?.Effect ?? descriptor.Effect,
                action?.PrivilegeRequirement ?? descriptor.PrivilegeRequirement));
        return _api.EvaluateRequirementsAsync(new PackageApiRequest(request.Operation, request.Query, request.PackageId,
            request.Source, request.Version, request.Options, request.Selectors, request.Filters, request.ResultLimit,
            request.EngineTarget, request.Action, request.Arguments),
            cancellationToken);
    }

    public async ValueTask<PackageOperationResult> ExecuteAsync(PackageOperationRequest request,
        IProgress<PackageProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!Declared.TryGetValue(request.Operation, out PackageOperationDescriptor? descriptor))
            return new(PackageResultCategory.UnsupportedOption,
                DiagnosticKey: PackageMessageKey.OperationUndeclared, OperationStarted: PackageOperationStarted.No);
        PackageActionDescriptor? selectedAction = descriptor.Actions?.FirstOrDefault(action =>
            string.Equals(action.Name, request.Action, StringComparison.OrdinalIgnoreCase));
        if (descriptor.ActionRequired && request.Action is null)
            return new(PackageResultCategory.InvalidRequest,
                DiagnosticKey: PackageMessageKey.ActionRequired, OperationStarted: PackageOperationStarted.No);
        if (request.Action is not null && selectedAction is null)
            return new(PackageResultCategory.UnsupportedOption,
                DiagnosticKey: PackageMessageKey.ActionUnsupported, OperationStarted: PackageOperationStarted.No);
        if (descriptor.Effect == PackageOperationEffect.ChangesState && string.IsNullOrWhiteSpace(request.PackageId))
            return new(PackageResultCategory.InvalidRequest, DiagnosticKey: PackageMessageKey.PackageIdentifierRequired,
                OperationStarted: PackageOperationStarted.No);
        if (request.Operation == PackageOperation.Show && string.IsNullOrWhiteSpace(request.Query)
            && string.IsNullOrWhiteSpace(request.PackageId) && (request.Selectors is null || request.Selectors.Count == 0))
            return new(PackageResultCategory.InvalidRequest, DiagnosticKey: PackageMessageKey.SearchCriteriaRequired,
                OperationStarted: PackageOperationStarted.No);
        if (request.Operation is not (PackageOperation.Install or PackageOperation.Upgrade or PackageOperation.Show
            or PackageOperation.Download or PackageOperation.Repair or PackageOperation.Uninstall) && request.Version is not null)
            return new(PackageResultCategory.UnsupportedOption,
                DiagnosticKey: PackageMessageKey.VersionOptionUnsupported,
                OperationStarted: PackageOperationStarted.No);

        if (request.Options?.Any(option => !(selectedAction?.Options ?? descriptor.Options).Any(allowed =>
                allowed.RequestField is null && string.Equals(option.Name, allowed.Name, StringComparison.OrdinalIgnoreCase))) == true)
            return new(PackageResultCategory.UnsupportedOption,
                DiagnosticKey: PackageMessageKey.OptionUnsupported, OperationStarted: PackageOperationStarted.No);

        string? source = request.Operation == PackageOperation.Source
            ? WinGetComOperationTables.ResolveCatalogName(request) : request.Source;
        if (selectedAction?.RequiredOptions.Any(name => request.Options?.Any(option =>
                string.Equals(name, option.Name, StringComparison.OrdinalIgnoreCase)) != true) == true
            || (request.Operation == PackageOperation.Source && selectedAction?.Effect == PackageOperationEffect.ChangesState
                && string.IsNullOrWhiteSpace(source)))
            return new(PackageResultCategory.InvalidRequest,
                DiagnosticKey: PackageMessageKey.RequiredOptionMissing, OperationStarted: PackageOperationStarted.No);

        PackageApiResult result = await _api.InvokeAsync(new PackageApiRequest(request.Operation,
            request.Query, request.PackageId, source, request.Version, request.Options,
            request.Selectors, request.Filters, request.ResultLimit, request.EngineTarget, selectedAction?.Name, request.Arguments), progress,
            cancellationToken).ConfigureAwait(false);

        bool catalogPrivilegeRejected = WinGetComResultStage.IsCatalogAdminPreflight(result);
        PackageResultCategory category = catalogPrivilegeRejected ? PackageResultCategory.PrivilegeInsufficient
            : request.Operation == PackageOperation.Upgrade && unchecked((uint)result.ExtendedErrorCode) == 0x8A150114u
                ? PackageResultCategory.NoApplicableUpgrade
                : result.Category ?? MapStatus(result.StatusDomain, result.StatusName);
        return new(category,
            new RawResultCode(RawResultDomain.WinGetComStatus, result.StatusValue, result.StatusName),
            StructuredData: string.IsNullOrWhiteSpace(result.Data) ? null
                : JsonSerializer.Deserialize(result.Data, PackageJsonContext.Default.JsonElement),
            RebootRequired: result.RebootRequired,
            StandardError: null,
            ExtendedRawCode: result.ExtendedErrorCode == 0 ? null
                : new RawResultCode(RawResultDomain.HResult, unchecked((uint)result.ExtendedErrorCode)),
            OperationStarted: catalogPrivilegeRejected ? PackageOperationStarted.No : result.OperationStarted, EngineInformation: result.EngineInformation,
            InstallerRawCode: result.InstallerErrorCode is uint code ? new RawResultCode(RawResultDomain.InstallerExitCode, code) : null);
    }

    private static PackageResultCategory MapStatus(PackageApiStatusDomain domain, string status) =>
        WinGetComStatusTables.Map(domain, status);
}
