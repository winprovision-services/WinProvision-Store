using System.Text;
using System.Text.Json;
using Microsoft.Management.Configuration;
using Windows.Foundation.Collections;
using WinProvision.Packages.Contracts;

namespace WinProvision.Adapters.WinGet.Com;

public abstract partial class WinGetComApiAdapterBase
{
    private static async ValueTask<PackageApiResult> ProcessUnitAsync(ConfigurationStaticFunctions statics,
        ConfigurationProcessor processor, ConfigurationSet set, PackageApiRequest request,
        IReadOnlyDictionary<string, string> options, bool synchronous, Action markSubmitted, CancellationToken token)
    {
        ConfigurationUnit? unit = set.Units.FirstOrDefault(item =>
            string.Equals(item.Identifier, options["unit"], StringComparison.OrdinalIgnoreCase));
        if (unit is null)
            return new(0, string.Empty, 0, Category: PackageResultCategory.NothingApplicable,
                OperationStarted: PackageOperationStarted.No);

        switch (request.Action)
        {
            case "unit-details":
            {
                ConfigurationUnitDetailFlags flags = options.TryGetValue("unit-detail-flags", out string? names)
                    ? names.Split(',', StringSplitOptions.TrimEntries).Select(ReadEnum<ConfigurationUnitDetailFlags>)
                        .Aggregate((left, right) => left | right) : ConfigurationUnitDetailFlags.ReadOnly;
                GetConfigurationUnitDetailsResult details = synchronous ? processor.GetUnitDetails(unit, flags)
                    : await processor.GetUnitDetailsAsync(unit, flags).AsTask(token).ConfigureAwait(false);
                return UnitData(details.Unit, details.ResultInformation, details.Details?.ModuleName);
            }
            case "unit-settings":
            {
                GetConfigurationUnitSettingsResult result = synchronous ? processor.GetUnitSettings(unit)
                    : await processor.GetUnitSettingsAsync(unit).AsTask(token).ConfigureAwait(false);
                return UnitSettingsData(statics, set, unit, result.ResultInformation,
                    result.Settings is { } settings ? [settings] : []);
            }
            case "all-unit-settings":
            {
                GetAllConfigurationUnitSettingsResult result = synchronous ? processor.GetAllUnitSettings(unit)
                    : await processor.GetAllUnitSettingsAsync(unit).AsTask(token).ConfigureAwait(false);
                return UnitSettingsData(statics, set, unit, result.ResultInformation, result.Settings);
            }
            case "apply-unit":
            {
                markSubmitted();
                ApplyConfigurationUnitResult result = synchronous ? processor.ApplyUnit(unit)
                    : await processor.ApplyUnitAsync(unit).AsTask(token).ConfigureAwait(false);
                return UnitData(result.Unit, result.ResultInformation, result.State.ToString())
                    with { RebootRequired = result.RebootRequired };
            }
            case "test-unit":
            {
                TestConfigurationUnitResult result = synchronous ? processor.TestUnit(unit)
                    : await processor.TestUnitAsync(unit).AsTask(token).ConfigureAwait(false);
                ConfigurationUnitResult data = DescribeUnitResult(result.Unit, result.ResultInformation, result.TestResult.ToString());
                return new((int)result.TestResult, result.TestResult.ToString(), result.ResultInformation?.ResultCode?.HResult ?? 0,
                    Data: JsonSerializer.Serialize(data, ConfigurationJson.Default.ConfigurationUnitResult),
                    StatusDomain: PackageApiStatusDomain.ConfigurationTestResult, OperationStarted: PackageOperationStarted.Yes);
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(request));
        }
    }

    private static PackageApiResult UnitData(ConfigurationUnit unit, IConfigurationUnitResultInformation? result, string? detail)
    {
        ConfigurationUnitResult row = DescribeUnitResult(unit, result, detail);
        return ConfigurationData(row, ConfigurationJson.Default.ConfigurationUnitResult,
            row.HResult == 0 ? PackageResultCategory.Success : PackageResultCategory.InternalFailure, row.HResult);
    }

    private static PackageApiResult UnitSettingsData(ConfigurationStaticFunctions statics, ConfigurationSet original,
        ConfigurationUnit unit, IConfigurationUnitResultInformation? result, IEnumerable<ValueSet> settings)
    {
        int hresult = result?.ResultCode?.HResult ?? 0;
        if (hresult != 0)
            return UnitData(unit, result, null);

        string[] serialized = settings.Select(values =>
        {
            ConfigurationSet set = statics.CreateConfigurationSet();
            set.SchemaVersion = original.SchemaVersion;
            ConfigurationUnit item = statics.CreateConfigurationUnit();
            item.Type = unit.Type;
            item.Identifier = unit.Identifier;
            item.Intent = unit.Intent;
            item.Settings = values;
            set.Units.Add(item);
            return SerializeConfigurationSet(set);
        }).ToArray();
        return ConfigurationData(serialized, ConfigurationJson.Default.StringArray);
    }

    private static string SerializeConfigurationSet(ConfigurationSet set)
    {
        using var buffer = new MemoryStream();
        using (var stream = buffer.AsOutputStream())
            set.Serialize(stream);
        return Encoding.UTF8.GetString(buffer.ToArray());
    }
}
