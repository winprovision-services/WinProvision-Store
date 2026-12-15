using WinProvision.Contracts.Operations;
using WinProvision.Contracts.Packages;
using WinProvision.Gui.Shell;
using WinProvision.Orchestration;
using Xunit;

namespace WinProvision.Gui.Tests;

/// <summary>BLOCO-31: shell da GUI ligado ao motor (navegação, estado da barra lateral e barra de operações).</summary>
public sealed class MainWindowViewModelTests
{
    private static MultiProviderOrchestrator NewOrchestrator(OperationHistory? history = null)
        => new(new ProviderRegistry(), history);

    /// <summary>Todas as seções: topo, rodapé e menu "Mais", na ordem em que aparecem na barra lateral.</summary>
    private static List<NavItem> AllSections(MainWindowViewModel vm) =>
        [.. vm.NavItems, .. vm.FooterNavItems, .. vm.MoreNavItems];

    [Fact]
    public void NavigationExposesEveryPlannedPageInSidebarOrder()
    {
        using var orchestrator = NewOrchestrator();
        var vm = new MainWindowViewModel(orchestrator);

        Assert.Equal(
            ["Discover", "Updates", "Installed", "Bundles", "Provisioning", "Managers", "Settings", "Lan", "Logs"],
            AllSections(vm).Select(item => item.Key).ToArray());

        Assert.Equal(
            ["BLOCO-32", "BLOCO-33", "BLOCO-33", "BLOCO-34", "BLOCO-35", "BLOCO-35", "BLOCO-36", "BLOCO-35", "BLOCO-35"],
            AllSections(vm).Select(item => item.PlannedBlock).ToArray());
    }

    [Fact]
    public void FooterHoldsManagersAndSettingsAndMoreHoldsLanAndLogs()
    {
        using var orchestrator = NewOrchestrator();
        var vm = new MainWindowViewModel(orchestrator);

        Assert.Equal(["Managers", "Settings"], vm.FooterNavItems.Select(item => item.Key).ToArray());
        Assert.Equal(["Lan", "Logs"], vm.MoreNavItems.Select(item => item.Key).ToArray());
    }

    [Fact]
    public void FirstPageIsSelectedByDefault()
    {
        using var orchestrator = NewOrchestrator();
        var vm = new MainWindowViewModel(orchestrator);

        Assert.Equal("Descobrir", vm.CurrentPageTitle);
        Assert.Contains("BLOCO-32", vm.CurrentPageNote);
    }

    [Fact]
    public void ChangingSelectedPageUpdatesTitleAndNote()
    {
        using var orchestrator = NewOrchestrator();
        var vm = new MainWindowViewModel(orchestrator);

        vm.SelectNav(AllSections(vm).Single(item => item.Key == "Settings"));

        Assert.Equal("Configurações", vm.CurrentPageTitle);
        Assert.Contains("BLOCO-36", vm.CurrentPageNote);
    }

    [Fact]
    public void ToggleSidebarSwitchesBetweenRailAndExpandedWidths()
    {
        using var orchestrator = NewOrchestrator();
        var vm = new MainWindowViewModel(orchestrator);

        Assert.True(vm.SidebarLabelsVisible);
        Assert.Equal(250, vm.SidebarWidth);

        vm.ToggleSidebarCommand.Execute(null);

        Assert.False(vm.SidebarLabelsVisible);
        Assert.Equal(64, vm.SidebarWidth);
    }

    [Fact]
    public void OperationsBarIsEmptyWhenHistoryHasNoEntries()
    {
        using var orchestrator = NewOrchestrator();
        var vm = new MainWindowViewModel(orchestrator);

        Assert.Empty(vm.Operations);
        Assert.False(vm.OperationsPanelHasItems);
        Assert.Equal("Nenhuma operação registrada", vm.OperationsHeaderText);
    }

    [Fact]
    public void OperationsBarShowsMostRecentHistoryFirstAndMapsStatus()
    {
        var history = new OperationHistory(capacity: 10);
        var identity = new PackageIdentity(ProviderIds.WinGet, "Contoso.App");
        history.Add("Install", identity, OperationResult.Ok("instalado"));
        history.Add("Upgrade", identity, OperationResult.Fail(OperationErrorCode.None, "falhou"));

        using var orchestrator = NewOrchestrator(history);
        var vm = new MainWindowViewModel(orchestrator);

        Assert.Equal(2, vm.Operations.Count);
        Assert.Equal("Upgrade Contoso.App", vm.Operations[0].Title);
        Assert.True(vm.Operations[0].IsFailed);
        Assert.Equal("Install Contoso.App", vm.Operations[1].Title);
        Assert.True(vm.Operations[1].IsSucceeded);
        Assert.Equal("2 operações", vm.OperationsHeaderText);
    }

    [Fact]
    public void RefreshOperationsPicksUpNewHistoryEntries()
    {
        var history = new OperationHistory(capacity: 10);
        using var orchestrator = NewOrchestrator(history);
        var vm = new MainWindowViewModel(orchestrator);
        Assert.Empty(vm.Operations);

        history.Add("Uninstall", new PackageIdentity(ProviderIds.Chocolatey, "git"), OperationResult.CancelledResult());
        vm.RefreshOperations();

        Assert.Single(vm.Operations);
        Assert.True(vm.Operations[0].IsCanceled);
    }
}
