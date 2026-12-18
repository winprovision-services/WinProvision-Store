using Xunit;
using WinProvision.Contracts.Execution;
using WinProvision.Core.Process;
using WinProvision.Core.Storage;
using WinProvision.Providers.WinGet.Bootstrap;
using WinProvision.Providers.WinGet.Catalog;
using WinProvision.Providers.WinGet.Installer;
using WinProvision.Providers.WinGet.Interop;
using WinProvision.Providers.WinGet.Inventory;
using WinProvision.Providers.WinGet.Orchestrator;

namespace WinProvision.Providers.Tests;

public sealed class WinGetUpgradeFilterTests
{
    private const string Listing = """
        Name           Id             Version  Available  Source
        --------------------------------------------------------
        Microsoft Edge Microsoft.Edge 1.0.0    2.0.0      winget
        """;

    [Theory]
    [InlineData(true, "msi", "msi", 0)] // Edge do Windows: não há como aplicar
    [InlineData(true, "msi", "exe", 1)] // o manifesto mudou de tipo: dá para reinstalar
    [InlineData(true, "exe", "exe", 1)]
    [InlineData(false, "msi", "msi", 1)] // instalado por MSI: atualização normal
    public async Task HidesOnlyUpgradesThatCannotBeApplied(bool nonMsi, string newType, string installedType, int expected)
    {
        var runner = new FakeProcessRunner(options =>
        {
            var arguments = options.Arguments.ToList();
            var output = arguments[0] != "show"
                ? Listing
                : "Found Microsoft Edge [Microsoft.Edge]\nVersion: x\nInstaller:\n  Installer Type: "
                    + (arguments.Contains("2.0.0") ? newType : installedType);
            return new ProcessRunResult(0, output, string.Empty, TimedOut: false);
        });
        var files = new FakeWinGetFiles();
        files.ExistingFiles.Add(files.WinGetAlias);
        var client = new WinGetClient(runner, new FakeToolLocator(), files);
        var environment = new FakeExecutionEnvironment(PrivilegeLevel.StandardUser);
        var orchestrator = new WinGetOrchestrator(
            client,
            new WinGetBootstrap(client, files, environment),
            new WinGetCatalog(client),
            new WinGetInventory(client, technology: new Probe(nonMsi)),
            new WinGetInstaller(client, _ => Task.CompletedTask),
            environment);

        var result = await orchestrator.GetUpgradesAsync();

        Assert.True(result.IsSuccess, result.Message);
        Assert.Equal(expected, result.Value!.Count);
    }

    private sealed class Probe(bool nonMsi) : IInstallTechnologyProbe
    {
        public bool IsNonMsiInstall(string? displayName, string? version) => nonMsi;
    }
}
