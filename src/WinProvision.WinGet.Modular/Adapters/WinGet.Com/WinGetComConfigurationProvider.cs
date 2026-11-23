using System.Text.Json;
using Microsoft.Management.Configuration;
using WinProvision.Packages.Contracts;

namespace WinProvision.Adapters.WinGet.Com;

public abstract partial class WinGetComApiAdapterBase
{
    private static PackageApiResult DescribeSetProcessor(IConfigurationSetProcessor processor) =>
        ConfigurationData(new ProviderCapabilities(processor is IFindUnitProcessorsSetProcessor,
            processor is IConfigurationGroupProcessor), ConfigurationJson.Default.ProviderCapabilities);

    private static ConfigurationUnit? SelectProviderUnit(ConfigurationSet set, string identifier) =>
        set.Units.FirstOrDefault(item => string.Equals(item.Identifier, identifier, StringComparison.OrdinalIgnoreCase));

    private static PackageApiResult MissingProviderUnit() => new(0, string.Empty, 0,
        Category: PackageResultCategory.NothingApplicable, OperationStarted: PackageOperationStarted.No);

    private static PackageApiResult InspectProviderUnit(IConfigurationSetProcessor processor,
        ConfigurationSet set, string action, string identifier, Action markSubmitted)
    {
        ConfigurationUnit? unit = SelectProviderUnit(set, identifier);
        if (unit is null)
            return MissingProviderUnit();

        if (action == "provider-unit-details")
        {
            IConfigurationUnitProcessorDetails? details = processor.GetUnitProcessorDetails(unit, ConfigurationUnitDetailFlags.ReadOnly);
            return details is null ? MissingProviderUnit() :
                ConfigurationData(new ConfigurationProcessorData(details.UnitType, details.ModuleName, details.Version,
                    details.UnitDescription, details.IsLocal), ConfigurationJson.Default.ConfigurationProcessorData);
        }

        markSubmitted();
        return UnitData(processor.CreateUnitProcessor(unit).Unit, null, null);
    }

    private static PackageApiResult InvokeProviderUnit(ConfigurationStaticFunctions statics,
        IConfigurationSetProcessorFactory factory, ConfigurationSet set, string action, string identifier, Action markSubmitted)
    {
        ConfigurationUnit? unit = SelectProviderUnit(set, identifier);
        if (unit is null)
            return MissingProviderUnit();

        markSubmitted();
        IConfigurationUnitProcessor processor = factory.CreateSetProcessor(set).CreateUnitProcessor(unit);
        switch (action)
        {
            case "provider-get-all":
            {
                if (processor is not IGetAllSettingsConfigurationUnitProcessor extended)
                    return UnsupportedProviderInterface();
                IGetAllSettingsResult result = extended.GetAllSettings();
                return UnitSettingsData(statics, set, result.Unit, result.ResultInformation, result.Settings);
            }
            case "provider-get-units":
            {
                if (processor is not IGetAllUnitsConfigurationUnitProcessor extended)
                    return UnsupportedProviderInterface();
                IGetAllUnitsResult result = extended.GetAllUnits();
                int code = result.ResultInformation?.ResultCode?.HResult ?? 0;
                return ConfigurationData(result.Units.Select(item => DescribeUnitResult(item, item.ResultInformation, null)).ToArray(),
                    ConfigurationJson.Default.ConfigurationUnitResultArray, code == 0 ? PackageResultCategory.Success : PackageResultCategory.InternalFailure, code);
            }
            case "provider-apply":
            {
                IApplySettingsResult result = processor.ApplySettings();
                return UnitData(result.Unit, result.ResultInformation, null)
                    with { RebootRequired = result.RebootRequired };
            }
            case "provider-test":
            {
                ITestSettingsResult result = processor.TestSettings();
                return ProviderTestData(result);
            }
            case "provider-get":
            {
                IGetSettingsResult result = processor.GetSettings();
                return UnitSettingsData(statics, set, result.Unit, result.ResultInformation,
                    result.Settings is { } settings ? [settings] : []);
            }
            default:
                return new(0, string.Empty, 0, Category: PackageResultCategory.UnsupportedOption);
        }
    }

    private static PackageApiResult UnsupportedProviderInterface() => new(0, string.Empty, unchecked((int)0x80004002),
        Category: PackageResultCategory.UnsupportedOption, OperationStarted: PackageOperationStarted.Unknown);

    private static PackageApiResult ProviderTestData(ITestSettingsResult result)
    {
        ConfigurationUnitResult row = DescribeUnitResult(result.Unit, result.ResultInformation, result.TestResult.ToString());
        return new((int)result.TestResult, result.TestResult.ToString(), row.HResult,
            Data: JsonSerializer.Serialize(row, ConfigurationJson.Default.ConfigurationUnitResult),
            StatusDomain: PackageApiStatusDomain.ConfigurationTestResult, OperationStarted: PackageOperationStarted.Yes);
    }

    private static FindUnitProcessorsOptions BuildDiscoveryOptions(ConfigurationStaticFunctions statics,
        IReadOnlyDictionary<string, string> options)
    {
        FindUnitProcessorsOptions finder = statics.CreateFindUnitProcessorsOptions();
        finder.UnitDetailFlags = options.TryGetValue("unit-detail-flags", out string? detailFlags)
            ? detailFlags.Split(',', StringSplitOptions.TrimEntries).Select(ReadEnum<ConfigurationUnitDetailFlags>)
                .Aggregate((left, right) => left | right) : ConfigurationUnitDetailFlags.ReadOnly;
        if (options.TryGetValue("search-paths", out string? paths)) finder.SearchPaths = paths;
        if (options.TryGetValue("search-paths-exclusive", out string? exclusive)) finder.SearchPathsExclusive = ReadBoolean(exclusive);
        return finder;
    }
    private static PackageApiResult FindProviderUnits(ConfigurationStaticFunctions statics, IConfigurationSetProcessor processor,
        IReadOnlyDictionary<string, string> options, Action markSubmitted)
    {
        if (processor is not IFindUnitProcessorsSetProcessor discovery)
            return UnsupportedProviderInterface();

        FindUnitProcessorsOptions find = BuildDiscoveryOptions(statics, options);
        markSubmitted();
        var rows = discovery.FindUnitProcessors(find).Select(item => new ConfigurationProcessorData(item.UnitType,
            item.ModuleName, item.Version, item.UnitDescription, item.IsLocal)).ToArray();
        return ConfigurationData(rows, ConfigurationJson.Default.ConfigurationProcessorDataArray);
    }

    private static async Task<PackageApiResult> InvokeProviderGroupAsync(IConfigurationSetProcessorFactory factory,
        ConfigurationSet set, PackageApiRequest request, IReadOnlyDictionary<string, string> options,
        IProgress<PackageProgress>? progress, Action markSubmitted, CancellationToken cancellationToken)
    {
        ConfigurationUnit? unit = null;
        if (options.TryGetValue("unit", out string? identifier))
        {
            unit = SelectProviderUnit(set, identifier);
            if (unit is null)
                return MissingProviderUnit();
        }

        markSubmitted();
        IConfigurationSetProcessor setProcessor = factory.CreateSetProcessor(set);
        object provider = unit is null ? setProcessor : setProcessor.CreateUnitProcessor(unit);
        if (provider is not IConfigurationGroupProcessor group)
            return UnsupportedProviderInterface();

        if (request.Action == "provider-test-group")
        {
            ITestGroupSettingsResult result = await group.TestGroupSettingsAsync((_, item) =>
                ReportGroupProgress(item.Unit)).AsTask(cancellationToken).ConfigureAwait(false);
            var data = new ConfigurationTestData(result.TestResult.ToString(), result.UnitResults.Select(item =>
                DescribeUnitResult(item.Unit, item.ResultInformation, item.TestResult.ToString())).ToArray());
            return new((int)result.TestResult, result.TestResult.ToString(), result.ResultInformation?.ResultCode?.HResult ?? 0,
                Data: JsonSerializer.Serialize(data, ConfigurationJson.Default.ConfigurationTestData),
                StatusDomain: PackageApiStatusDomain.ConfigurationTestResult, OperationStarted: PackageOperationStarted.Yes);
        }

        IApplyGroupSettingsResult applied = await group.ApplyGroupSettingsAsync((_, item) =>
            ReportGroupProgress(item.Unit)).AsTask(cancellationToken).ConfigureAwait(false);
        int code = applied.ResultInformation?.ResultCode?.HResult ?? 0;
        var rows = applied.UnitResults.Select(item => DescribeUnitResult(item.Unit,
            item.State == ConfigurationUnitState.Completed ? item.ResultInformation : null, item.State.ToString())).ToArray();
        return ConfigurationData(rows, ConfigurationJson.Default.ConfigurationUnitResultArray,
            code == 0 ? PackageResultCategory.Success : PackageResultCategory.InternalFailure, code)
            with { RebootRequired = applied.RebootRequired };

        void ReportGroupProgress(ConfigurationUnit item) =>
            progress?.Report(new(request.Operation, PackageProgressPhase.Install, RawMessage: item.Identifier));
    }

    private sealed record ProviderCapabilities(bool FindUnitProcessors, bool GroupProcessing);
}
