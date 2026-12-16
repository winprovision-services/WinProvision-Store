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
    public void PlanReflectsSelectionAndProductSetsChannel()
    {
        var vm = Create();
        vm.SelectedProduct = vm.Products.Single(p => p.Value == "ProPlus2024Volume");
        vm.SelectedArchitecture = vm.Architectures.Single(a => a.Value == "32");
        vm.Apps.Single(a => a.Id == "Teams").IsIncluded = false;
        vm.RemoveMsi = true;

        var plan = vm.BuildPlan();

        Assert.Equal("PerpetualVL2024", plan.Channel);
        Assert.Equal("32", plan.Architecture);
        Assert.Equal(["pt-br"], plan.Languages);
        Assert.Equal(["Teams"], plan.ExcludedApps);
        Assert.True(plan.RemoveMsi);
    }

    [Fact]
    public async Task InstallNeedsToolSourceAndConfirmation()
    {
        var withoutTool = Create(url: "");
        await withoutTool.InstallAsync();
        Assert.Contains("SHA-256", withoutTool.StatusMessage);

        _confirm = false;
        await Create().InstallAsync();
        Assert.Empty(_installed);

        _confirm = true;
        var vm = Create();
        await vm.InstallAsync();
        Assert.Single(_installed);
        Assert.Equal("Office instalado.", vm.StatusMessage);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task DownloadShowsEngineFailure()
    {
        var vm = Create(result: OperationResult.Fail(OperationErrorCode.Timeout, "Tempo esgotado."));

        await vm.DownloadAsync(@"C:\cache");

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
            await Create(url: "").ExportAsync(path);

            Assert.Contains("O365ProPlusRetail", await File.ReadAllTextAsync(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
