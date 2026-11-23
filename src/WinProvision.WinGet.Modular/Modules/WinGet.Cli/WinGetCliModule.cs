using WinProvision.Packages.Contracts;

namespace WinProvision.Modules.WinGet.Cli;

public sealed partial class WinGetCliModule : IPackageModule
{
    private readonly ICommandProcessPort _process;
    private readonly IReadOnlyDictionary<int, WinGetCliDocumentedMetadata.ReturnCodeEntry> _codes;

    public WinGetCliModule(ICommandProcessPort process)
    {
        _process = process ?? throw new ArgumentNullException(nameof(process));
        WinGetCliDocumentedMetadata.ReturnCodeCatalog codes = WinGetCliDocumentedMetadata.LoadCodes();
        if (!string.Equals(codes.Revision, WinGetCliDocumentedMetadata.Revision, StringComparison.Ordinal))
            throw new InvalidDataException();
        _codes = codes.Entries.ToDictionary(entry => checked((int)entry.Decimal));
    }

    public PackageModuleDescriptor Descriptor { get; } = CreateDescriptor();
    internal IReadOnlyList<WinGetCliDocumentedMetadata.ReturnCodeEntry> DocumentedReturnCodes =>
        WinGetCliDocumentedMetadata.LoadCodes().Entries;

    public ValueTask<PackageOperationRequirements> EvaluateRequirementsAsync(PackageOperationRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        PackageOperationDescriptor? operation = Descriptor.Operations.FirstOrDefault(item => item.Operation == request.Operation);
        PackageActionDescriptor? action = operation?.Actions?.FirstOrDefault(item =>
            string.Equals(item.Name, request.Action, StringComparison.OrdinalIgnoreCase));
        PackageOperationEffect effect = action?.Effect ?? operation?.Effect ?? PackageOperationEffect.Unknown;
        PackagePrivilegeRequirement requirement = action?.PrivilegeRequirement
            ?? operation?.PrivilegeRequirement ?? PackagePrivilegeRequirement.Unknown;
        if (WinGetCliOperationTables.IsStateChangingVariant(request))
            effect = PackageOperationEffect.ChangesState;
        if (WinGetCliOperationTables.RequiresAdminSettingPrivilege(request))
            return ValueTask.FromResult(new PackageOperationRequirements(PackageOperationEffect.ChangesState,
                PackagePrivilegeRequirement.RequiresElevation));
        // The CLI has no documented structured preflight for a remote package's selected installer.
        if (requirement == PackagePrivilegeRequirement.DependsOnRequest)
            requirement = PackagePrivilegeRequirement.Unknown;
        return ValueTask.FromResult(new PackageOperationRequirements(effect, requirement));
    }

    public async ValueTask<PackageOperationResult> ExecuteAsync(PackageOperationRequest request,
        IProgress<PackageProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!TryBuildArguments(request, out List<string>? arguments, out PackageResultCategory failure,
                out PackageMessageKey? diagnosticKey))
            return new(failure, DiagnosticKey: diagnosticKey, OperationStarted: PackageOperationStarted.No);

        var commandProgress = progress is null ? null : new Progress<ProcessCommandProgress>(update =>
            progress.Report(new PackageProgress(request.Operation, PackageProgressPhase.ProcessOutput, RawMessage:
                string.Join(Environment.NewLine, new[] { update.StandardOutput, update.StandardError }
                    .Where(value => !string.IsNullOrEmpty(value))))));
        OperationDefinition? definition = Definitions.GetValueOrDefault(request.Operation);
        PackageOption? structuredOutput = definition is null ? null
            : (request.Options ?? []).FirstOrDefault(option =>
                definition.Options.TryGetValue(option.Name, out OperationOptionDescriptor? descriptor)
                && ReadOption(definition, request.Action, descriptor).StructuredOutput != StructuredOutputKind.None);
        StructuredOutputKind outputKind = structuredOutput is not null
            && definition!.Options.TryGetValue(structuredOutput.Name, out OperationOptionDescriptor? outputDescriptor)
            ? ReadOption(definition, request.Action, outputDescriptor).StructuredOutput
            : definition?.DefaultOutput ?? StructuredOutputKind.None;
        ProcessCommandResult result;
        try
        {
            result = await _process.RunAsync(arguments!, structuredOutput?.Value, outputKind,
                commandProgress, cancellationToken, request.InputData).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return new(PackageResultCategory.Cancelled, OperationStarted: PackageOperationStarted.Unknown);
        }
        catch (Exception)
        {
            return new(PackageResultCategory.EngineFailure, DiagnosticKey: PackageMessageKey.EngineFailure,
                OperationStarted: PackageOperationStarted.Unknown);
        }
        if (result.ExitCode == 0)
            return new(PackageResultCategory.Success, new RawResultCode(RawResultDomain.ProcessExitCode, 0),
                StructuredData: result.StructuredData, StandardOutput: result.StandardOutput, StandardError: result.StandardError,
                StructuredFiles: result.StructuredFiles, OperationStarted: PackageOperationStarted.Yes,
                EngineInformation: request.Operation switch
                {
                    PackageOperation.Info => WinGetCliVersionOutput.ReadInfo(result.StandardOutput),
                    PackageOperation.Version => WinGetCliVersionOutput.Read(result.StandardOutput),
                    _ => null
                });

        _codes.TryGetValue(result.ExitCode, out WinGetCliDocumentedMetadata.ReturnCodeEntry? entry);
        PackageResultCategory category = entry is null ? PackageResultCategory.Unknown : ParseCategory(entry.Category);
        bool? reboot = category == PackageResultCategory.RebootRequired;
        return new(category,
            new RawResultCode(RawResultDomain.ProcessExitCode, result.ExitCode, entry?.Symbol),
            DiagnosticKey: result.ExitCode == unchecked((int)0x8A150002)
                ? PackageMessageKey.ArgumentsRejectedByEngine : PackageMessageKey.OperationResult,
            StructuredData: result.StructuredData ?? (category == PackageResultCategory.AmbiguousMatch
                ? WinGetCliAmbiguousCandidates.Read(result.StandardOutput, request)
                : null),
            RebootRequired: reboot,
            StandardOutput: result.StandardOutput,
            StandardError: result.StandardError,
            StructuredFiles: result.StructuredFiles,
            OperationStarted: entry?.BeforeStartForSinglePackageInstallOrUpgrade == true
                && WinGetCliOperationTables.IsSinglePackageInstallOrUpgrade(request)
                ? PackageOperationStarted.No
                : entry?.OperationStarted ?? PackageOperationStarted.Unknown);
    }

    internal bool TryBuildArguments(PackageOperationRequest request, out List<string>? arguments,
        out PackageResultCategory failure, out PackageMessageKey? error)
    {
        arguments = null;
        failure = PackageResultCategory.InvalidRequest;
        error = null;
        if (!Definitions.TryGetValue(request.Operation, out OperationDefinition? definition))
        {
            error = PackageMessageKey.OperationUndeclared;
            return false;
        }

        string? selectedAction = definition.Actions.FirstOrDefault(action =>
            string.Equals(action, request.Action, StringComparison.OrdinalIgnoreCase));
        if (request.Action is not null && selectedAction is null)
        {
            error = PackageMessageKey.ActionUnsupported;
            return false;
        }
        if ((definition.ActionRequired && selectedAction is null) || !WinGetCliOperationTables.IsDocumentedRootRequest(request))
        {
            error = PackageMessageKey.ActionRequired;
            return false;
        }
        if (request.PackageId is not null && !definition.Options.ContainsKey(WinGetCliRequestOptionTable.Id))
        {
            failure = PackageResultCategory.UnsupportedOption;
            error = PackageMessageKey.PackageIdentifierUnsupported;
            return false;
        }
        if (request.PackageId is not null && (request.Options ?? Array.Empty<PackageOption>()).Any(option =>
                string.Equals(option.Name, WinGetCliRequestOptionTable.Id, StringComparison.OrdinalIgnoreCase)))
        {
            error = PackageMessageKey.PackageIdentifierDuplicated;
            return false;
        }
        if (request.Query is not null && definition.QueryOptionName is null && !definition.AllowsQuery)
        {
            error = PackageMessageKey.QueryUnsupported;
            return false;
        }
        if (request.InputData is not null && definition.DefaultOutput != StructuredOutputKind.JsonLines)
        {
            failure = PackageResultCategory.UnsupportedOption;
            error = PackageMessageKey.OptionUnsupported;
            return false;
        }
        string[]? positionalNames = selectedAction is null ? null : definition.PositionalOptions?.GetValueOrDefault(selectedAction);
        if (request.Arguments is { Count: > 0 })
        {
            int expectedCount = positionalNames?.Length ?? (selectedAction is null ? 0 : definition.ActionArgumentCounts.GetValueOrDefault(selectedAction));
            bool multiQuery = definition.MaxPositionalQueries > 0
                && request.Arguments.Count + (request.Query is null ? 0 : 1) <= definition.MaxPositionalQueries;
            if (!multiQuery && (expectedCount == 0 || request.Arguments.Count != expectedCount))
            {
                error = PackageMessageKey.PositionalArgumentsMismatch;
                return false;
            }
        }
        else if (selectedAction is not null && definition.ActionArgumentCounts.TryGetValue(selectedAction, out int requiredCount)
            && requiredCount > 0)
        {
            error = PackageMessageKey.ActionArgumentsRequired;
            return false;
        }

        var suppliedOptions = new List<PackageOption>();
        if (request.Query is not null && definition.QueryOptionName is not null)
            suppliedOptions.Add(new PackageOption(definition.QueryOptionName, request.Query));
        if (request.PackageId is not null) suppliedOptions.Add(new PackageOption(WinGetCliRequestOptionTable.Id, request.PackageId));
        if (request.Source is not null) suppliedOptions.Add(new PackageOption(WinGetCliRequestOptionTable.Source, request.Source));
        if (request.Version is not null) suppliedOptions.Add(new PackageOption(WinGetCliRequestOptionTable.Version, request.Version));
        suppliedOptions.AddRange(request.Options ?? Array.Empty<PackageOption>());
        if (positionalNames is not null && request.Arguments is { Count: > 0 } positionalArguments)
            suppliedOptions.AddRange(positionalNames.Zip(positionalArguments, (name, value) => new PackageOption(name, value)));

        foreach (OperationOptionDescriptor required in definition.Options.Values.Where(option => option.Required))
        {
            if (!suppliedOptions.Any(option => string.Equals(option.Name, required.Name, StringComparison.OrdinalIgnoreCase)))
            {
                error = PackageMessageKey.RequiredOptionMissing;
                return false;
            }
        }

        if (suppliedOptions.Any(option => string.Equals(option.Name, WinGetCliRequestOptionTable.Action, StringComparison.OrdinalIgnoreCase)))
        {
            error = PackageMessageKey.ActionUnsupported;
            return false;
        }
        if (selectedAction is not null && definition.ActionOptions.TryGetValue(selectedAction, out IReadOnlySet<string>? allowedForAction))
        {
            foreach (PackageOption option in suppliedOptions)
            {
                if (!allowedForAction.Contains(option.Name))
                {
                    failure = PackageResultCategory.UnsupportedOption;
                    error = PackageMessageKey.OptionUnsupported;
                    return false;
                }
            }
        }

        if (selectedAction is not null && definition.RequiredActionOptions.TryGetValue(selectedAction,
                out IReadOnlySet<string>? requiredOptions))
        {
            foreach (string requiredOption in requiredOptions)
            {
                bool provided = suppliedOptions.Any(option => string.Equals(option.Name, requiredOption, StringComparison.OrdinalIgnoreCase));
                if (!provided)
                {
                    error = PackageMessageKey.RequiredOptionMissing;
                    return false;
                }
            }
        }

        if (selectedAction is not null && definition.RequiredActionOptionGroups.TryGetValue(selectedAction,
                out IReadOnlyList<IReadOnlySet<string>>? requiredGroups))
        {
            foreach (IReadOnlySet<string> group in requiredGroups)
            {
                if (!suppliedOptions.Any(option => group.Contains(option.Name) && IsEnabled(definition, selectedAction, option)))
                {
                    error = PackageMessageKey.RequiredOptionGroupMissing;
                    return false;
                }
            }
        }

        foreach (IReadOnlySet<string> group in definition.RequiredOptionGroups ?? [])
        {
            if (!suppliedOptions.Any(option => group.Contains(option.Name) && IsEnabled(definition, selectedAction, option)))
            {
                error = PackageMessageKey.RequiredOptionGroupMissing;
                return false;
            }
        }

        IReadOnlyList<IReadOnlySet<string>> exclusiveGroups = selectedAction is not null
            && definition.ExclusiveActionOptionGroups.TryGetValue(selectedAction, out IReadOnlyList<IReadOnlySet<string>>? actionGroups)
                ? actionGroups : definition.ExclusiveOptionGroups;
        foreach (IReadOnlySet<string> group in exclusiveGroups)
        {
            string[] selected = suppliedOptions.Where(option => group.Contains(option.Name) && IsEnabled(definition, selectedAction, option))
                .Select(option => option.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (selected.Length > 1)
            {
                error = PackageMessageKey.ExclusiveOptionsConflict;
                return false;
            }
        }

        var values = new List<PackageOption>();
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (PackageOption option in suppliedOptions)
        {
            if (!definition.Options.TryGetValue(option.Name, out OperationOptionDescriptor? descriptor))
            {
                failure = PackageResultCategory.UnsupportedOption;
                error = PackageMessageKey.OptionUnsupported;
                return false;
            }
            int count = counts.GetValueOrDefault(descriptor.Name) + 1;
            if (count > descriptor.MaxOccurrences)
            {
                error = PackageMessageKey.OptionDuplicated;
                return false;
            }
            counts[descriptor.Name] = count;
            values.Add(new(descriptor.Name, option.Value));
        }

        arguments = selectedAction is null ? [definition.Command] : [definition.Command, selectedAction];

        if (request.Query is not null && definition.QueryOptionName is null)
        {
            arguments.Add(request.Query);
        }
        if (request.Arguments is not null)
            arguments.AddRange(request.Arguments);

        foreach ((string name, string value) in values)
        {
            if (request.Arguments is { Count: > 0 } && positionalNames?.Contains(name, StringComparer.OrdinalIgnoreCase) == true)
                continue;
            OperationOptionDescriptor descriptor = ReadOption(definition, selectedAction, definition.Options[name]);
            if (!descriptor.TakesValue)
            {
                if (!bool.TryParse(value, out bool enabled))
                {
                    error = PackageMessageKey.BooleanOptionExpected;
                    return false;
                }
                if (enabled) arguments.Add(WinGetCliRequestOptionTable.Prefix + name);
                continue;
            }
            arguments.Add(WinGetCliRequestOptionTable.Prefix + name);
            arguments.Add(value);
        }
        return true;
    }

    private static bool IsEnabled(OperationDefinition definition, string? action, PackageOption option) =>
        definition.Options.TryGetValue(option.Name, out OperationOptionDescriptor? descriptor)
        && (ReadOption(definition, action, descriptor).TakesValue || !bool.TryParse(option.Value, out bool enabled) || enabled);

    private static OperationOptionDescriptor ReadOption(OperationDefinition definition, string? action,
        OperationOptionDescriptor option) => action is null ? option :
        definition.ActionOptionMetadata?.GetValueOrDefault(action)?.FirstOrDefault(item =>
            string.Equals(item.Name, option.Name, StringComparison.OrdinalIgnoreCase)) ?? option;

    private static PackageModuleDescriptor CreateDescriptor() => new(PackageCapability.Packages,
        Definitions.Values.Select(definition =>
        {
            (PackageOperationEffect effect, PackagePrivilegeRequirement privilege) = definition.Operation switch
            {
                PackageOperation.Search or PackageOperation.Show or PackageOperation.List
                    or PackageOperation.Features or PackageOperation.Help or PackageOperation.Info
                    or PackageOperation.Version or PackageOperation.Hash or PackageOperation.Validate
                    or PackageOperation.Export or PackageOperation.Experimental or PackageOperation.Complete => (PackageOperationEffect.ReadOnly,
                        PackagePrivilegeRequirement.DoesNotRequireElevation),
                PackageOperation.Install or PackageOperation.Upgrade or PackageOperation.Uninstall
                    or PackageOperation.Repair or PackageOperation.Resume or PackageOperation.Download or PackageOperation.Import => (PackageOperationEffect.ChangesState,
                        PackagePrivilegeRequirement.DependsOnRequest),
                _ => (PackageOperationEffect.Unknown, PackagePrivilegeRequirement.Unknown)
            };
            return new PackageOperationDescriptor(definition.Operation,
            definition.Options.Values.ToArray(), definition.DocumentationUri, WinGetCliDocumentedMetadata.Revision,
            definition.Actions.Select(action =>
            {
                IReadOnlySet<string> actionOptionNames = definition.ActionOptions.TryGetValue(action, out IReadOnlySet<string>? declared)
                    ? declared : definition.Options.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
                IReadOnlySet<string> requiredNames = definition.RequiredActionOptions.TryGetValue(action,
                    out IReadOnlySet<string>? required) ? required : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                IReadOnlyList<IReadOnlyList<string>> requiredGroups = definition.RequiredActionOptionGroups.TryGetValue(action,
                    out IReadOnlyList<IReadOnlySet<string>>? groups)
                    ? groups.Select(group => (IReadOnlyList<string>)group.ToArray()).ToArray()
                    : Array.Empty<IReadOnlyList<string>>();
                IReadOnlyList<IReadOnlyList<string>> exclusiveGroups = definition.ExclusiveActionOptionGroups.TryGetValue(action,
                    out IReadOnlyList<IReadOnlySet<string>>? conflicts)
                    ? conflicts.Select(group => (IReadOnlyList<string>)group.ToArray()).ToArray()
                    : Array.Empty<IReadOnlyList<string>>();
                OperationOptionDescriptor[] actionOptions = definition.Options.Values
                    .Where(option => actionOptionNames.Contains(option.Name))
                    .Select(option => ReadOption(definition, action, option) with { Required = requiredNames.Contains(option.Name) }).ToArray();
                return new PackageActionDescriptor(action, actionOptions, requiredNames.ToArray(),
                    definition.PositionalOptions?.GetValueOrDefault(action)?.Length
                        ?? definition.ActionArgumentCounts.GetValueOrDefault(action), definition.DocumentationUri,
                    WinGetCliDocumentedMetadata.Revision, requiredGroups, exclusiveGroups,
                    Effect: definition.ReadOnlyActions?.Contains(action) == true
                        ? PackageOperationEffect.ReadOnly : definition.ChangingActions?.Contains(action) == true
                            ? PackageOperationEffect.ChangesState : PackageOperationEffect.Unknown,
                    PrivilegeRequirement: definition.AdminActions?.Contains(action) == true
                        ? PackagePrivilegeRequirement.RequiresElevation : PackagePrivilegeRequirement.Unknown,
                    SinceVersion: definition.ActionVersions?.GetValueOrDefault(action));
        }).ToArray(), definition.ActionRequired, definition.QueryOptionName,
            definition.ExclusiveOptionGroups.Select(group => (IReadOnlyList<string>)group.ToArray()).ToArray(),
            effect, privilege, definition.SinceVersion);
        }).ToArray());

    private static readonly IReadOnlyDictionary<PackageOperation, OperationDefinition> Definitions = BuildDefinitions();

    private static IReadOnlyDictionary<PackageOperation, OperationDefinition> BuildDefinitions() =>
        WinGetCliOperationTables.Definitions;
    internal static PackageResultCategory ParseCategory(string category) => category switch
    {
        nameof(PackageResultCategory.AlreadyInstalled) => PackageResultCategory.AlreadyInstalled,
        nameof(PackageResultCategory.RebootRequired) => PackageResultCategory.RebootRequired,
        nameof(PackageResultCategory.Cancelled) => PackageResultCategory.Cancelled,
        nameof(PackageResultCategory.PrivilegeInsufficient) => PackageResultCategory.PrivilegeInsufficient,
        nameof(PackageResultCategory.PrivilegeContextProhibited) => PackageResultCategory.PrivilegeContextProhibited,
        nameof(PackageResultCategory.NoApplicableInstaller) => PackageResultCategory.NoApplicableInstaller,
        nameof(PackageResultCategory.NoApplicableUpgrade) => PackageResultCategory.NoApplicableUpgrade,
        nameof(PackageResultCategory.PackageNotFound) => PackageResultCategory.PackageNotFound,
        nameof(PackageResultCategory.AmbiguousMatch) => PackageResultCategory.AmbiguousMatch,
        nameof(PackageResultCategory.IntegrityFailure) => PackageResultCategory.IntegrityFailure,
        nameof(PackageResultCategory.DownloadFailure) => PackageResultCategory.DownloadFailure,
        nameof(PackageResultCategory.AgreementRequired) => PackageResultCategory.AgreementRequired,
        nameof(PackageResultCategory.AuthenticationRequired) => PackageResultCategory.AuthenticationRequired,
        nameof(PackageResultCategory.PolicyBlocked) => PackageResultCategory.PolicyBlocked,
        nameof(PackageResultCategory.CatalogOrSourceFailure) => PackageResultCategory.CatalogOrSourceFailure,
        nameof(PackageResultCategory.ManifestFailure) => PackageResultCategory.ManifestFailure,
        nameof(PackageResultCategory.InvalidRequest) => PackageResultCategory.InvalidRequest,
        nameof(PackageResultCategory.InstallerFailure) => PackageResultCategory.InstallerFailure,
        nameof(PackageResultCategory.InternalFailure) => PackageResultCategory.InternalFailure,
        _ => PackageResultCategory.Unknown
    };

    internal sealed record OperationDefinition(PackageOperation Operation, string Command, string DocumentationUri,
        IReadOnlyDictionary<string, OperationOptionDescriptor> Options, string? QueryOptionName, bool AllowsQuery,
        IReadOnlyList<string> Actions, bool ActionRequired, IReadOnlyDictionary<string, int> ActionArgumentCounts,
        IReadOnlyDictionary<string, IReadOnlySet<string>> ActionOptions,
        IReadOnlyDictionary<string, IReadOnlySet<string>> RequiredActionOptions,
        IReadOnlyDictionary<string, IReadOnlyList<IReadOnlySet<string>>> RequiredActionOptionGroups,
        IReadOnlyList<IReadOnlySet<string>> ExclusiveOptionGroups,
        IReadOnlyDictionary<string, IReadOnlyList<IReadOnlySet<string>>> ExclusiveActionOptionGroups,
        Version? SinceVersion, IReadOnlyDictionary<string, Version>? ActionVersions,
        IReadOnlySet<string>? ReadOnlyActions, IReadOnlySet<string>? ChangingActions, IReadOnlySet<string>? AdminActions,
        IReadOnlyDictionary<string, string[]>? PositionalOptions,
        IReadOnlyDictionary<string, IReadOnlyList<OperationOptionDescriptor>>? ActionOptionMetadata,
        IReadOnlyList<IReadOnlySet<string>>? RequiredOptionGroups, StructuredOutputKind DefaultOutput,
        int MaxPositionalQueries);

}
