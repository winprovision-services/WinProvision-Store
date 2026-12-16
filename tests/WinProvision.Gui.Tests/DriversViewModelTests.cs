using WinProvision.Contracts.Extensions;
using WinProvision.Contracts.Operations;
using WinProvision.Gui.Features.Extensions.Drivers;
using Xunit;

namespace WinProvision.Gui.Tests;

public sealed class DriversViewModelTests
{
    private sealed class Fake : IDriverUpdatesExtension
    {
        public List<string> RolledBack { get; } = [];

        public Task<OperationResult<WindowsUpdateScan>> ScanAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok(new WindowsUpdateScan(
            [
                new() { Id = "a", Title = "NVIDIA", DriverClass = "Display", DeviceName = "GPU" },
                new() { Id = "b", Title = "Realtek", DriverClass = "MEDIA", Optional = true },
            ], false)));

        public Task<OperationResult<WindowsUpdateInstallReport>> InstallAsync(IReadOnlyCollection<string> updateIds) =>
            Task.FromResult(OperationResults.Ok(new WindowsUpdateInstallReport([], false)));

        public Task<OperationResult<IReadOnlyList<InstalledDriver>>> ListInstalledAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(OperationResults.Ok<IReadOnlyList<InstalledDriver>>(
            [
                new() { InstanceId = "1", DeviceName = "GPU", DriverClass = "DISPLAY" },
                new() { InstanceId = "2", DeviceName = "Chipset", DriverClass = "SYSTEM" },
            ]));

        public Task<OperationResult<bool>> RollbackAsync(string instanceId)
        {
            RolledBack.Add(instanceId);
            return Task.FromResult(OperationResults.Ok(false));
        }
    }

    [Fact]
    public async Task Scan_FiltersAndCountsSelection()
    {
        var model = new DriversViewModel(new Fake(), (_, _, _) => Task.FromResult(true));
        await model.ScanCommand.ExecuteAsync(null);

        Assert.Equal("2 atualizações disponíveis • 2 dispositivos", model.Summary);
        Assert.Equal(2, model.VisibleItems.Count);
        Assert.Contains(model.Actions, a => a.Label == "Atualizar selecionados (1)");

        model.SelectFilter(model.Filters[2]);
        Assert.Equal(3, model.VisibleItems.Count);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task Rollback_OnlyAfterConfirmation(bool confirmed, int calls)
    {
        var fake = new Fake();
        var model = new DriversViewModel(fake, (_, _, _) => Task.FromResult(confirmed));
        await model.ScanCommand.ExecuteAsync(null);
        model.SelectFilter(model.Filters[2]);

        var row = model.VisibleItems.Cast<DriverRow>().Single(r => r.Installed is not null);
        row.ItemActionCommand!.Execute(row);

        Assert.Equal(calls, fake.RolledBack.Count);
    }

    [Fact]
    public async Task CheckedInstalledRows_RevertTogether()
    {
        var fake = new Fake();
        var model = new DriversViewModel(fake, (_, _, _) => Task.FromResult(true));
        await model.ScanCommand.ExecuteAsync(null);
        model.SelectFilter(model.Filters[2]);
        model.VisibleItems.Cast<DriverRow>().Single(r => r.Installed is not null).IsSelected = true;

        Assert.Contains(model.Actions, a => a.IsVisible && a.Label == "Reverter selecionados (1)");
        Assert.Contains(model.Actions, a => a.Label == "Atualizar selecionados (1)");
        await model.RollbackSelectedCommand.ExecuteAsync(null);

        Assert.Equal(["2"], fake.RolledBack);
    }
}
