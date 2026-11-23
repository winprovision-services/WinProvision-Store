using WinProvision.Adapters.WinGet.Cli.Process;
using WinProvision.Modules.WinGet.Cli;
using WinProvision.Packages.Contracts;
using Xunit;
using Xunit.Abstractions;

namespace WinProvision.Modules.WinGet.Cli.Tests;

public sealed class WinGetCliEnvironmentTests(ITestOutputHelper output)
{
    [WinGetAvailableFact]
    [Trait("Category", "WinGet-Environment")]
    public async Task Synthetic_read_query_preserves_category_and_raw_exit_code()
    {
        var module = new WinGetCliModule(new WinGetProcessAdapter());
        PackageOperationResult version = await module.ExecuteAsync(
            new(PackageOperation.Version), null, CancellationToken.None);
        output.WriteLine($"CLI version: {version.StandardOutput?.Trim()}");
        Assert.NotNull(version.EngineInformation);

        var request = new PackageOperationRequest(PackageOperation.Search,
            Query: Guid.NewGuid().ToString("N"),
            Options: [new("disable-interactivity", "true")]);

        PackageOperationResult result = await module.ExecuteAsync(request, null, CancellationToken.None);

        output.WriteLine($"CLI category={result.Category} raw={result.RawCode?.Value} symbol={result.RawCode?.Symbol}");
        Assert.Equal(PackageResultCategory.PackageNotFound, result.Category);
        Assert.Equal(-1978335212, result.RawCode?.Value);
        Assert.Equal("APPINSTALLER_CLI_ERROR_NO_APPLICATIONS_FOUND", result.RawCode?.Symbol);
        Assert.Equal(PackageOperationStarted.No, result.OperationStarted);
    }
}

public sealed class WinGetAvailableFactAttribute : FactAttribute
{
    public WinGetAvailableFactAttribute()
    {
        if (!FindExecutable("winget.exe"))
            Skip = "winget.exe is unavailable on PATH; WinGet-Environment integration cannot run.";
    }

    private static bool FindExecutable(string fileName) => Environment.GetEnvironmentVariable("PATH")?
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
        .Any(directory => File.Exists(Path.Combine(directory, fileName))) == true;
}
