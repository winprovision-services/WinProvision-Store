using WinProvision.Contracts.Operations;
using WinProvision.Core.Process;
using WinProvision.Providers.WinGet.Interop;
using WinProvision.Providers.WinGet.Inventory;
using Xunit;

namespace WinProvision.Providers.Tests;

public sealed class WinGetInventoryTests
{
    private static readonly int[] FiveColumnWidths = [28, 32, 14, 14, 10];
    private static readonly int[] FourColumnWidths = [28, 32, 14, 10];

    private static (WinGetInventory Inventory, FakeProcessRunner Runner) Build(Func<ProcessRunOptions, ProcessRunResult> handler)
    {
        var runner = new FakeProcessRunner(handler);
        var files = new FakeWinGetFiles();
        files.ExistingFiles.Add(files.WinGetAlias);
        return (new WinGetInventory(new WinGetClient(runner, new FakeToolLocator(), files)), runner);
    }

    private static ProcessRunResult Ok(string stdout) => new(0, stdout, string.Empty, false);

    private static ProcessRunResult Exit(int code) => new(code, string.Empty, string.Empty, false);

    private static string Table(int[] widths, string[] header, params string[][] rows)
    {
        var lines = new List<string>
        {
            WinGetTableFixture.Row(widths, header),
            WinGetTableFixture.Separator(100),
        };
        lines.AddRange(rows.Select(r => WinGetTableFixture.Row(widths, r)));
        return string.Join('\n', lines);
    }

    [Fact]
    public async Task ListInstalledReadsAvailableColumnWhenPresentAndSkipsFooter()
    {
        var output = Table(
            FiveColumnWidths,
            ["Name", "Id", "Version", "Available", "Source"],
            ["Git", "Git.Git", "2.45.1", "2.47.1", "winget"],
            ["7-Zip 24.07 (x64)", "7zip.7zip", "24.07", string.Empty, "winget"]) + "\n\n3 pacotes instalados.";
        var (inventory, _) = Build(_ => Ok(output));

        var result = await inventory.ListInstalledAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.Count);
        Assert.Equal("Git.Git", result.Value[0].Identity.PackageId);
        Assert.Equal("2.45.1", result.Value[0].InstalledVersion);
        Assert.Equal("2.47.1", result.Value[0].AvailableVersion);
        Assert.Equal("7-Zip 24.07 (x64)", result.Value[1].Name);
        Assert.Null(result.Value[1].AvailableVersion);
        Assert.Equal("winget", result.Value[1].Identity.Source);
    }

    [Fact]
    public async Task ListInstalledWithoutAvailableColumnUsesFourthColumnAsSource()
    {
        var output = Table(
            FourColumnWidths,
            ["Name", "Id", "Version", "Source"],
            ["Git", "Git.Git", "2.47.1", "winget"]);
        var (inventory, _) = Build(_ => Ok(output));

        var result = await inventory.ListInstalledAsync();

        Assert.Equal("2.47.1", result.Value![0].InstalledVersion);
        Assert.Null(result.Value[0].AvailableVersion);
        Assert.Equal("winget", result.Value[0].Identity.Source);
    }

    [Fact]
    public async Task ListInstalledWithNoApplicationsIsAnEmptySuccess()
    {
        var (inventory, _) = Build(_ => Exit(unchecked((int)0x8A150014)));

        var result = await inventory.ListInstalledAsync();

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }

    [Fact]
    public async Task ListUpgradesKeepsOnlyRowsWithAnAvailableVersion()
    {
        var output = Table(
            FiveColumnWidths,
            ["Nome", "Id", "Versão", "Disponível", "Origem"],
            ["Git", "Git.Git", "2.45.1", "2.47.1", "winget"],
            ["Node.js", "OpenJS.NodeJS", "22.1.0", string.Empty, "winget"],
            ["Python", "Python.Python.3.12", "3.12.1", "3.12.4", "winget"]) + "\n\n2 atualizações disponíveis.";
        var (inventory, runner) = Build(_ => Ok(output));

        var result = await inventory.ListUpgradesAsync();

        Assert.Equal(["Git.Git", "Python.Python.3.12"], result.Value!.Select(p => p.Identity.PackageId).ToArray());
        Assert.Equal("3.12.4", result.Value![1].AvailableVersion);
        Assert.Equal(["upgrade", "--disable-interactivity"], runner.Calls[0].Arguments.ToArray());
    }

    [Fact]
    public async Task ListUpgradesWithNoUpgradeMessageIsAnEmptySuccess()
    {
        var (inventory, _) = Build(_ => Ok("Nenhuma atualização aplicável foi encontrada.\n"));

        var result = await inventory.ListUpgradesAsync();

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }

    [Fact]
    public async Task ListInstalledReportsNonZeroExitAsProcessFailure()
    {
        var (inventory, _) = Build(_ => Exit(1603));

        var result = await inventory.ListInstalledAsync();

        Assert.Equal(OperationErrorCode.ProcessNonZeroExit, result.ErrorCode);
        Assert.Equal(1603, result.NativeExitCode);
    }

    [Fact]
    public async Task ListInstalledWithLocationWithoutArpReaderLeavesLocationEmpty()
    {
        var output = Table(FourColumnWidths, ["Name", "Id", "Version", "Source"], ["Git", "Git.Git", "2.47.1", "winget"]);
        var (inventory, _) = Build(_ => Ok(output));

        var result = await inventory.ListInstalledWithLocationAsync();

        Assert.Single(result.Value!);
        Assert.Equal("Git.Git", result.Value![0].Package.Identity.PackageId);
        Assert.Null(result.Value[0].InstallLocation);
    }

    [Fact]
    public async Task ListPinsParsesRowsAndTreatsNoPinsMessageAsEmpty()
    {
        var pinned = Table(FourColumnWidths, ["Name", "Id", "Version", "Source"], ["Git", "Git.Git", "2.47.1", "winget"]);
        var (inventory, _) = Build(_ => Ok(pinned));

        var withPins = await inventory.ListPinsAsync();
        Assert.Equal("Git.Git", withPins.Value![0].PackageId);
        Assert.Equal("2.47.1", withPins.Value[0].Version);

        var (empty, _) = Build(_ => Ok("Não há pins para listar.\n"));
        var noPins = await empty.ListPinsAsync();
        Assert.True(noPins.IsSuccess);
        Assert.Empty(noPins.Value!);
    }
}
