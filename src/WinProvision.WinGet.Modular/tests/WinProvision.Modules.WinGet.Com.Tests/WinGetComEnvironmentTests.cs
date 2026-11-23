using WinProvision.Adapters.WinGet.Com;
using WinProvision.Packages.Contracts;
using Xunit;
using Xunit.Abstractions;

namespace WinProvision.Modules.WinGet.Com.Tests;

public sealed class WinGetComEnvironmentTests
{
    private const string ReadQuery = "synthetic-query";
    private readonly ITestOutputHelper _output;

    public WinGetComEnvironmentTests(ITestOutputHelper output) => _output = output;

    [Fact]
    [Trait("Category", "COM-Read-Unpackaged")]
    [Trait("Category", "COM-Environment")]
    public async Task Out_of_process_activation_failure_is_engine_failure_and_did_not_start()
    {
        PackageApiResult result = await new WinGetOutOfProcessComApiAdapter().InvokeAsync(
            new PackageApiRequest(PackageOperation.Search, Query: ReadQuery), null, CancellationToken.None);

        _output.WriteLine($"OOP status={result.StatusName} value=0x{unchecked((uint)result.StatusValue):X8} category={result.Category} started={result.OperationStarted}");

        Assert.Equal(unchecked((int)0x80073D54), result.StatusValue);
        Assert.Equal("ComException", result.StatusName);
        Assert.Equal(PackageResultCategory.EngineFailure, result.Category);
        Assert.Equal(PackageOperationStarted.No, result.OperationStarted);
    }

    [ComInProcessFact]
    [Trait("Category", "COM-Read-InProcess")]
    [Trait("Category", "COM-Environment")]
    public async Task In_process_activation_searches_the_catalog_without_package_identity()
    {
        PackageApiResult result = await new WinGetInProcessComApiAdapter().InvokeAsync(
            new PackageApiRequest(PackageOperation.Search, Query: ReadQuery), null, CancellationToken.None);

        _output.WriteLine($"INPROC status={result.StatusName} value=0x{unchecked((uint)result.StatusValue):X8} category={result.Category} data={result.Data}");

        Assert.Equal("Ok", result.StatusName);
        Assert.NotNull(result.Data);
    }

}

public sealed class ComInProcessFactAttribute : FactAttribute
{
    public ComInProcessFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("WINPROVISION_COM_INTEGRATION") != "1")
            Skip = "Set WINPROVISION_COM_INTEGRATION=1 and run with -r win-x64 to enable native in-process COM integration.";
    }
}
