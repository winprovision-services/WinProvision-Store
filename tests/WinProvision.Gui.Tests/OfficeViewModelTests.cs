using WinProvision.Contracts.Operations;
using WinProvision.Gui.Features.Office;
using WinProvision.Providers.Provisioning.Office;
using Xunit;

namespace WinProvision.Gui.Tests;

public sealed class OfficeViewModelTests
{
    private readonly List<OfficeDeploymentPlan> _installed = [];
    private bool _confirm = true;

    private OfficeViewModel Create(string url = "https://example.test/odt.exe", OperationResult? result = null) => new(
        new OfficeActions(
            (_, plan, _, _) =>
            {
                _installed.Add(plan);
                return Task.FromResult(result ?? OperationResult.Ok());
            }),
        _ => Task.FromResult(_confirm),
        url,
        new string('a', 64));

    [Theory]
    [InlineData("Word", "office/media/word.png")]
    [InlineData("Visio", "office/media/visio-normalized.png")]
    [InlineData("OneDrive", "office/media/onedrive.png")]
    public void IconFilePointsToTheCdnMedia(string app, string? expected) =>
        Assert.Equal(expected, OfficeViewModel.IconFile(app));

    [Fact]
    public void DefaultsToHomeAndListsOnlyItsApps()
    {
        var vm = Create();

        var ids = vm.AvailableApps().Select(app => app.Id).ToList();

        Assert.Equal("HomeBusiness2024Retail", vm.SelectedProduct.Value);
        Assert.Contains("Word", ids);
        Assert.Contains("Visio", ids);
        Assert.DoesNotContain("Access", ids);
    }

    [Fact]
    public void SelectedAppsBecomeSuitePlanAndSeparateProducts()
    {
        var vm = Create();
        vm.SelectedArchitecture = vm.Architectures.Single(a => a.Value == "32");

        var plans = vm.BuildPlans(["Word", "Excel", "Visio"]);

        Assert.Equal(["HomeBusiness2024Retail", "VisioPro2024Volume"], plans.Select(p => p.ProductId));
        Assert.DoesNotContain("Word", plans[0].ExcludedApps);
        Assert.Contains("PowerPoint", plans[0].ExcludedApps);
        Assert.Equal("PerpetualVL2024", plans[1].Channel);
        Assert.Equal("32", plans[1].Architecture);
    }

    [Fact]
    public void SettingsRoundTripWithoutPersistingToolDefaults()
    {
        var vm = Create();
        vm.SelectedProduct = vm.Products.Single(p => p.Value == "O365ProPlusRetail");
        var stored = vm.ToSettings();

        var other = Create();
        other.Load(stored);

        Assert.Equal("", stored.ToolUrl);
        Assert.Equal(stored, other.ToSettings());
        Assert.Equal("https://example.test/odt.exe", other.ToolUrl);
    }

    [Fact]
    public async Task InstallNeedsToolSourceAndSingleConfirmation()
    {
        var withoutTool = Create(url: "");
        await withoutTool.InstallAsync(["Word"]);
        Assert.Contains("SHA-256", withoutTool.StatusMessage);

        _confirm = false;
        await Create().InstallAsync(["Word"]);
        Assert.Empty(_installed);

        _confirm = true;
        var vm = Create();
        await vm.InstallAsync(["Word", "Project"]);
        Assert.Equal(2, _installed.Count);
        Assert.Equal("Office instalado.", vm.StatusMessage);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task InstallShowsEngineFailure()
    {
        var vm = Create(result: OperationResult.Fail(OperationErrorCode.Timeout, "Tempo esgotado."));

        await vm.InstallAsync(["Word"]);

        Assert.Equal("Tempo esgotado.", vm.StatusMessage);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task ExportWritesConfigurationXml()
    {
        var path = Path.Combine(Path.GetTempPath(), $"office-{Guid.NewGuid():N}.xml");
        try
        {
            await Create(url: "").ExportAsync(["Word"], path);

            Assert.Contains("HomeBusiness2024Retail", await File.ReadAllTextAsync(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void DetectedOfficeSelectsItsProductAndApps()
    {
        var installed = new OfficeInstallation(
            ["O365ProPlusRetail"], "16.0.1", "64", "pt-br", "Current",
            new Dictionary<string, IReadOnlyList<string>> { ["O365ProPlusRetail"] = ["teams"] });
        var ok = Task.FromResult(OperationResult.Ok());
        var vm = new OfficeViewModel(
            new OfficeActions((_, _, _, _) => ok, () => installed),
            _ => Task.FromResult(true));

        vm.Refresh();

        Assert.Equal("O365ProPlusRetail", vm.SelectedProduct.Value);
        Assert.Contains("Word", vm.SelectedIds());
        Assert.DoesNotContain("Teams", vm.SelectedIds());
        Assert.DoesNotContain("Visio", vm.SelectedIds());
        Assert.Contains($"({vm.SelectedIds().Count})", vm.Actions.Last().Label);
        Assert.Contains("v16.0.1", vm.VisibleItems.First(row => row.Title == "Word").Subtitle);
        Assert.Equal("Instalado", vm.VisibleItems.First(row => row.Title == "Word").StatusText);
        Assert.Equal("Não instalado", vm.VisibleItems.First(row => row.Title == "Microsoft Teams").StatusText);
    }

    [Fact]
    public void ToolbarFiltersSelectsAndClearsKeepingHiddenChoices()
    {
        var vm = Create();
        vm.SelectAllCommand.Execute(null);

        Assert.True(vm.AllSelected);
        Assert.Equal(["Visio", "Project"], vm.ExtraRows.Select(row => (string)row.Source!));
        Assert.DoesNotContain(vm.SuiteRows, row => row.IsExtra);

        vm.StatusFilter = 1;
        Assert.Empty(vm.VisibleItems);
        Assert.False(vm.HasSuiteRows);
        Assert.NotEmpty(vm.SelectedIds());

        vm.ClearSelectionCommand.Execute(null);
        Assert.Empty(vm.SelectedIds());
    }
}
