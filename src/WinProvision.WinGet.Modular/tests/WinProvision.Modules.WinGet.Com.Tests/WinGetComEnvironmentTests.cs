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

    [ComInProcessFact]
    [Trait("Category", "COM-Environment")]
    public async Task Explicit_versions_with_cli_installer_also_have_a_com_installer()
    {
        var adapter = new WinGetInProcessComApiAdapter();
        foreach (string row in File.ReadLines(Path.Combine(AppContext.BaseDirectory, "installer-parity-cases.txt")))
        {
            string[] fields = row.Split('\t');
            string id = fields[0];
            string version = fields[1];
            var start = new System.Diagnostics.ProcessStartInfo("winget")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (string arg in new[] { "show", "--id", id, "--exact", "--source", "winget",
                "--version", version, "--disable-interactivity" })
                start.ArgumentList.Add(arg);

            using var process = System.Diagnostics.Process.Start(start)!;
            Task<string> stdout = process.StandardOutput.ReadToEndAsync();
            Task<string> stderr = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            string selected = await stdout;
            Assert.True(process.ExitCode == 0 && selected.Contains("SHA256:", StringComparison.OrdinalIgnoreCase),
                $"CLI did not select an installer for {id} {version}: {selected} {await stderr}");

            var result = await adapter.InvokeAsync(new PackageApiRequest(
                PackageOperation.Show, PackageId: id, Source: "winget", Version: version, Action: "installer"),
                null, CancellationToken.None);
            Assert.True(result.Category == PackageResultCategory.Success && result.Data is not null,
                $"COM did not select an installer for {id} {version}: {result.Category} ({result.ExtendedErrorCode:X8})");
        }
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
