using WinProvision.Contracts.Operations;
using WinProvision.Gui.Features.Office;
using WinProvision.Providers.Provisioning.Office;
using Xunit;

namespace WinProvision.Gui.Tests;

public sealed class OfficeViewModelTests
{
    private readonly List<OfficeDeploymentPlan> _installed = [];
    private readonly List<string> _folders = [];
    private bool _confirm = true;

    private OfficeViewModel Create(string url = "https://example.test/odt.exe", OperationResult? result = null) => new(
        new OfficeActions(
            (_, plan, _, _) =>
            {
                _installed.Add(plan);
                return Task.FromResult(result ?? OperationResult.Ok());
            },
            (_, _, folder, _, _) =>
            {
                _folders.Add(folder);
                return Task.FromResult(result ?? OperationResult.Ok());
            }),
        _ => Task.FromResult(_confirm),
        url,
        new string('a', 64));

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
    public async Task DownloadShowsEngineFailure()
    {
        var vm = Create(result: OperationResult.Fail(OperationErrorCode.Timeout, "Tempo esgotado."));

        await vm.DownloadAsync(["Word"], @"C:\cache");

        Assert.Equal([@"C:\cache"], _folders);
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
}
