using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Management.Configuration;
using WinProvision.Packages.Contracts;

namespace WinProvision.Adapters.WinGet.Com;

public abstract partial class WinGetComApiAdapterBase
{
    // ConfigurationProcessor in the pinned Configuration IDL and the upstream C# out-of-process sample.
    // https://github.com/microsoft/winget-cli/blob/v1.29.380/src/Microsoft.Management.Configuration/Microsoft.Management.Configuration.idl
    // https://github.com/microsoft/winget-cli/blob/v1.29.380/samples/MinimalCallers/C%23/Configuration-OutOfProc/Program.cs
    private static async ValueTask<PackageApiResult> RunConfigurationAsync(PackageApiRequest request,
        IProgress<PackageProgress>? progress, Action markSubmitted, CancellationToken cancellationToken)
    {
        var options = (request.Options ?? []).ToDictionary(item => item.Name, item => item.Value, StringComparer.OrdinalIgnoreCase);
        var statics = new ConfigurationStaticFunctions();
        if (request.Action == "ensure-available")
        {
            markSubmitted();
            var availability = statics.EnsureConfigurationAvailableAsync();
            availability.Progress = (_, completed) => progress?.Report(new(request.Operation, PackageProgressPhase.Download,
                CompletedUnits: completed));
            await availability.AsTask(cancellationToken).ConfigureAwait(false);
            return new(0, string.Empty, 0, Category: PackageResultCategory.Success, OperationStarted: PackageOperationStarted.Yes);
        }
        if (request.Action == "create-parameter")
            return InspectionValue(statics.CreateConfigurationParameter().Name);
        if (request.Action == "create-discovery-options")
            return InspectionValue(statics.CreateFindUnitProcessorsOptions().UnitDetailFlags.ToString());
        if (request.Action == "create-set")
            return ConfigurationData(DescribeSet(statics.CreateConfigurationSet()), ConfigurationJson.Default.ConfigurationSetData);
        if (request.Action == "create-unit")
            return UnitData(statics.CreateConfigurationUnit(), null, null);

        if (!statics.IsConfigurationAvailable)
            return new(0, string.Empty, 0, Category: PackageResultCategory.EngineFailure,
                OperationStarted: PackageOperationStarted.No);

        IConfigurationSetProcessorFactory? factory = options.TryGetValue("handler", out string? handler)
            ? await statics.CreateConfigurationSetProcessorFactoryAsync(handler).AsTask(cancellationToken).ConfigureAwait(false) : null;
        if (request.Action == "create-factory")
            return InspectionValue(factory!.MinimumLevel.ToString());

        ConfigurationProcessor processor = statics.CreateConfigurationProcessor(factory);
        if (request.Action == "create-processor")
            return ConfigurationData(new ConfigurationProcessorState(processor.ActivityIdentifier, processor.Caller,
                processor.MinimumLevel.ToString(), processor.GenerateTelemetryEvents),
                ConfigurationJson.Default.ConfigurationProcessorState);
        bool synchronous = options.TryGetValue("synchronous", out string? synchronousValue) && ReadBoolean(synchronousValue);
        if (options.TryGetValue("diagnostic-level", out string? level))
            processor.MinimumLevel = ReadEnum<DiagnosticLevel>(level);

        if (request.Action is "history" or "remove-history")
        {
            IList<ConfigurationSet> history = synchronous ? processor.GetConfigurationHistory()
                : await processor.GetConfigurationHistoryAsync().AsTask(cancellationToken).ConfigureAwait(false);
            if (request.Action == "remove-history")
            {
                Guid id = Guid.Parse(options["instance-id"]);
                ConfigurationSet? recorded = history.FirstOrDefault(item => item.InstanceIdentifier == id);
                if (recorded is null)
                    return new(0, string.Empty, 0, Category: PackageResultCategory.NothingApplicable,
                        OperationStarted: PackageOperationStarted.No);
                markSubmitted();
                recorded.Remove();
                return new(0, string.Empty, 0, Category: PackageResultCategory.Success,
                    OperationStarted: PackageOperationStarted.Yes);
            }
            return ConfigurationData(history.Select(DescribeSet).ToArray(), ConfigurationJson.Default.ConfigurationSetDataArray);
        }

        if (request.Action == "discover")
        {
            FindUnitProcessorsOptions finder = BuildDiscoveryOptions(statics, options);
            var rows = (synchronous ? processor.FindUnitProcessors(finder)
                : await processor.FindUnitProcessorsAsync(finder).AsTask(cancellationToken).ConfigureAwait(false))
                .Select(item => new ConfigurationProcessorData(item.UnitType, item.ModuleName, item.Version,
                    item.UnitDescription, item.IsLocal)).ToArray();
            return ConfigurationData(rows, ConfigurationJson.Default.ConfigurationProcessorDataArray);
        }

        OpenConfigurationSetResult opened = await OpenSetAsync(processor, options["file"], cancellationToken, synchronous).ConfigureAwait(false);
        if (opened.Set is not { } set) return ConfigurationFailure(opened);
        if (request.Action == "provider-discover")
            return FindProviderUnits(statics, factory!.CreateSetProcessor(set), options, markSubmitted);
        if (request.Action is "provider-apply-group" or "provider-test-group")
            return await InvokeProviderGroupAsync(factory!, set, request, options, progress, markSubmitted,
                cancellationToken).ConfigureAwait(false);
        if (request.Action == "provider-set")
            return DescribeSetProcessor(factory!.CreateSetProcessor(set));
        if (request.Action is "provider-unit" or "provider-unit-details")
            return InspectProviderUnit(factory!.CreateSetProcessor(set), set, request.Action, options["unit"], markSubmitted);
        if (request.Action is "provider-get-all" or "provider-apply" or "provider-test" or "provider-get")
            return InvokeProviderUnit(statics, factory!, set, request.Action, options["unit"], markSubmitted);

        if (request.Action is "unit-details" or "unit-settings" or "all-unit-settings" or "apply-unit" or "test-unit")
            return await ProcessUnitAsync(statics, processor, set, request, options, synchronous, markSubmitted,
                cancellationToken).ConfigureAwait(false);

        switch (request.Action)
        {
            case "copy-unit":
            {
                ConfigurationUnit? unit = set.Units.FirstOrDefault(item =>
                    string.Equals(item.Identifier, options["unit"], StringComparison.OrdinalIgnoreCase));
                if (unit is null)
                    return new(0, string.Empty, 0, Category: PackageResultCategory.NothingApplicable,
                        OperationStarted: PackageOperationStarted.No);

                ConfigurationUnit copy = unit.Copy();
                if (options.TryGetValue("intent", out string? intent))
                    copy.Intent = ReadEnum<ConfigurationUnitIntent>(intent);
                if (options.TryGetValue("security-context", out string? context))
                    copy.Environment.Context = ReadEnum<SecurityContext>(context);
                if (options.TryGetValue("processor-identifier", out string? processorIdentifier))
                    copy.Environment.ProcessorIdentifier = processorIdentifier;
                ConfigurationSet copiedSet = statics.CreateConfigurationSet();
                copiedSet.SchemaVersion = set.SchemaVersion;
                copiedSet.Units.Add(copy);
                return InspectionValue(SerializeConfigurationSet(copiedSet));
            }
            case "serialize-set":
                return InspectionValue(SerializeConfigurationSet(set));
            case "unit-environments":
                return ConfigurationData(set.GetUnitEnvironments().Select(environment => new ConfigurationEnvironmentData(
                    environment.Context.ToString(), environment.ProcessorIdentifier,
                    environment.ProcessorProperties.ToDictionary(item => item.Key, item => item.Value))).ToArray(),
                    ConfigurationJson.Default.ConfigurationEnvironmentDataArray);
            case "open":
                return ConfigurationData(DescribeSet(set), ConfigurationJson.Default.ConfigurationSetData);
            case "conflicts":
            {
                var sets = new List<ConfigurationSet> { set };
                if (options.TryGetValue("compare-file", out string? compareFile))
                {
                    OpenConfigurationSetResult comparison = await OpenSetAsync(processor, compareFile, cancellationToken, synchronous).ConfigureAwait(false);
                    if (comparison.Set is not { } other)
                        return ConfigurationFailure(comparison);
                    sets.Add(other);
                }

                bool includeHistory = options.TryGetValue("include-history", out string? include) && ReadBoolean(include);
                var rows = (synchronous ? processor.CheckForConflicts(sets, includeHistory)
                    : await processor.CheckForConflictsAsync(sets, includeHistory)
                    .AsTask(cancellationToken).ConfigureAwait(false)).Select(item => new ConfigurationConflictData(
                        item.Conflict.ToString(), item.FirstSet?.InstanceIdentifier, item.SecondSet?.InstanceIdentifier,
                        item.FirstUnit?.InstanceIdentifier, item.SecondUnit?.InstanceIdentifier,
                        item.Settings.Select(setting => setting.Name).ToArray())).ToArray();
                return ConfigurationData(rows, ConfigurationJson.Default.ConfigurationConflictDataArray);
            }
            case "units":
            {
                ConfigurationUnit? unit = set.Units.FirstOrDefault(item =>
                    string.Equals(item.Identifier, options["unit"], StringComparison.OrdinalIgnoreCase));
                if (unit is null)
                    return new(0, string.Empty, 0, Category: PackageResultCategory.NothingApplicable,
                        OperationStarted: PackageOperationStarted.No);
                GetAllConfigurationUnitsResult result = synchronous ? processor.GetAllUnits(unit)
                    : await processor.GetAllUnitsAsync(unit)
                    .AsTask(cancellationToken).ConfigureAwait(false);
                int error = result.ResultInformation?.ResultCode?.HResult ?? 0;
                var rows = result.Units.Select(item => DescribeUnitResult(item, item.ResultInformation, null)).ToArray();
                return ConfigurationData(rows, ConfigurationJson.Default.ConfigurationUnitResultArray,
                    error == 0 ? PackageResultCategory.Success : PackageResultCategory.InternalFailure, error);
            }
            case "details":
            {
                GetConfigurationSetDetailsResult result = synchronous ? processor.GetSetDetails(set, ConfigurationUnitDetailFlags.ReadOnly)
                    : await processor.GetSetDetailsAsync(set, ConfigurationUnitDetailFlags.ReadOnly)
                    .AsTask(cancellationToken).ConfigureAwait(false);
                ConfigurationUnitResult[] rows = result.UnitResults.Select(item =>
                    DescribeUnitResult(item.Unit, item.ResultInformation, item.Details?.ModuleName)).ToArray();
                return ConfigurationData(rows, ConfigurationJson.Default.ConfigurationUnitResultArray,
                    rows.Any(row => row.HResult != 0) ? PackageResultCategory.InternalFailure : PackageResultCategory.Success);
            }
            case "test":
            {
                TestConfigurationSetResult result = synchronous ? processor.TestSet(set)
                    : await processor.TestSetAsync(set)
                    .AsTask(cancellationToken).ConfigureAwait(false);
                var data = new ConfigurationTestData(result.TestResult.ToString(), result.UnitResults.Select(item =>
                    DescribeUnitResult(item.Unit, item.ResultInformation, item.TestResult.ToString())).ToArray());
                return new((int)result.TestResult, result.TestResult.ToString(), 0,
                    Data: JsonSerializer.Serialize(data, ConfigurationJson.Default.ConfigurationTestData),
                    StatusDomain: PackageApiStatusDomain.ConfigurationTestResult, OperationStarted: PackageOperationStarted.Yes);
            }
            case "apply":
            case "validate":
            {
                bool validate = request.Action == "validate";
                ApplyConfigurationSetFlags flags = validate ? ApplyConfigurationSetFlags.PerformConsistencyCheckOnly
                    : options.TryGetValue("do-not-overwrite", out string? newInstance) && ReadBoolean(newInstance)
                        ? ApplyConfigurationSetFlags.DoNotOverwriteMatchingOriginSet : ApplyConfigurationSetFlags.None;
                if (!validate && options.TryGetValue("apply-flags", out string? applyFlags))
                    flags |= applyFlags.Split(',', StringSplitOptions.TrimEntries).Select(ReadEnum<ApplyConfigurationSetFlags>)
                        .Aggregate((left, right) => left | right);
                if (!validate) markSubmitted();
                ApplyConfigurationSetResult result;
                if (synchronous)
                {
                    result = processor.ApplySet(set, flags);
                }
                else
                {
                    var operation = processor.ApplySetAsync(set, flags);
                    operation.Progress = (_, update) => progress?.Report(new(request.Operation, PackageProgressPhase.Install,
                        RawMessage: update.SetState.ToString()));
                    result = await operation.AsTask(cancellationToken).ConfigureAwait(false);
                }
                ConfigurationUnitResult[] rows = result.UnitResults.Select(item =>
                    DescribeUnitResult(item.Unit, item.ResultInformation, null)).ToArray();
                int hresult = result.ResultCode?.HResult ?? 0;
                return ConfigurationData(rows, ConfigurationJson.Default.ConfigurationUnitResultArray,
                    hresult == 0 ? PackageResultCategory.Success
                        : validate ? PackageResultCategory.ManifestFailure : PackageResultCategory.InstallerFailure, hresult);
            }
            default:
                return new(0, string.Empty, 0, Category: PackageResultCategory.UnsupportedOption,
                    OperationStarted: PackageOperationStarted.No);
        }
    }

    private static async Task<OpenConfigurationSetResult> OpenSetAsync(ConfigurationProcessor processor,
        string path, CancellationToken cancellationToken, bool synchronous = false)
    {
        await using FileStream input = File.OpenRead(path);
        using var stream = input.AsInputStream();
        return synchronous ? processor.OpenConfigurationSet(stream)
            : await processor.OpenConfigurationSetAsync(stream).AsTask(cancellationToken).ConfigureAwait(false);
    }

    private static PackageApiResult ConfigurationFailure(OpenConfigurationSetResult opened)
    {
        int hresult = opened.ResultCode?.HResult ?? 0;
        var data = new ConfigurationOpenFailure(opened.Field, opened.Value, opened.Line, opened.Column);
        return new(hresult, string.Empty, hresult,
            Data: JsonSerializer.Serialize(data, ConfigurationJson.Default.ConfigurationOpenFailure),
            Category: PackageResultCategory.ManifestFailure, OperationStarted: PackageOperationStarted.No);
    }

    private static ConfigurationSetData DescribeSet(ConfigurationSet set) =>
        new(set.InstanceIdentifier, set.Name, set.Origin, set.Path, set.SchemaVersion, set.State.ToString(),
            set.Units.Select(unit => DescribeUnitResult(unit, unit.ResultInformation, null)).ToArray());

    private static ConfigurationUnitResult DescribeUnitResult(ConfigurationUnit unit,
        IConfigurationUnitResultInformation? result, string? detail) =>
        new(unit.InstanceIdentifier, unit.Identifier, unit.Type, unit.State.ToString(),
            result?.ResultCode?.HResult ?? 0, result?.Description, result?.Details, detail);

    private static PackageApiResult ConfigurationData<T>(T data,
        System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo,
        PackageResultCategory category = PackageResultCategory.Success, int hresult = 0) =>
        new(hresult, string.Empty, hresult, Data: JsonSerializer.Serialize(data, typeInfo),
            Category: category, OperationStarted: PackageOperationStarted.Yes);

    private sealed record ConfigurationProcessorState(Guid ActivityIdentifier, string Caller, string MinimumLevel,
        bool GenerateTelemetryEvents);

    private sealed record ConfigurationEnvironmentData(string Context, string ProcessorIdentifier,
        IReadOnlyDictionary<string, string> ProcessorProperties);

    private sealed record ConfigurationSetData(Guid Id, string Name, string Origin, string Path, string SchemaVersion,
        string State, ConfigurationUnitResult[] Units);
    private sealed record ConfigurationUnitResult(Guid Id, string Identifier, string Type, string State, int HResult,
        string? Description, string? Details, string? Detail);
    private sealed record ConfigurationOpenFailure(string Field, string Value, uint Line, uint Column);
    private sealed record ConfigurationTestData(string Status, ConfigurationUnitResult[] Units);
    private sealed record ConfigurationProcessorData(string Type, string Module, string Version, string Description, bool IsLocal);
    private sealed record ConfigurationConflictData(string Kind, Guid? FirstSet, Guid? SecondSet, Guid? FirstUnit,
        Guid? SecondUnit, string[] Settings);

    [JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
    [JsonSerializable(typeof(ConfigurationSetData))]
    [JsonSerializable(typeof(ProviderCapabilities))]
    [JsonSerializable(typeof(ConfigurationProcessorState))]
    [JsonSerializable(typeof(ConfigurationEnvironmentData[]))]
    [JsonSerializable(typeof(ConfigurationSetData[]))]
    [JsonSerializable(typeof(ConfigurationUnitResult[]))]
    [JsonSerializable(typeof(ConfigurationOpenFailure))]
    [JsonSerializable(typeof(ConfigurationTestData))]
    [JsonSerializable(typeof(ConfigurationUnitResult))]
    [JsonSerializable(typeof(string[]))]
    [JsonSerializable(typeof(ConfigurationProcessorData[]))]
    [JsonSerializable(typeof(ConfigurationProcessorData))]
    [JsonSerializable(typeof(ConfigurationConflictData[]))]
    private sealed partial class ConfigurationJson : JsonSerializerContext;
}
