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
            ["Discover", "Updates", "Installed", "Bundles", "Provisioning", "Settings", "Managers", "History", "Lan", "Logs"],
            AllSections(vm).Select(item => item.Key).ToArray());

        Assert.Equal(
            ["BLOCO-32", "BLOCO-33", "BLOCO-33", "BLOCO-34", "BLOCO-35", "BLOCO-36", "BLOCO-35", "BLOCO-38", "BLOCO-35", "BLOCO-35"],
            AllSections(vm).Select(item => item.PlannedBlock).ToArray());
    }

    [Fact]
    public void EnabledExtensionsGoToMoreUntilPinned()
    {
        using var orchestrator = NewOrchestrator();
        var vm = new MainWindowViewModel(orchestrator);
        var main = vm.NavItems.Select(item => item.Key).ToArray();
        var more = vm.MoreNavItems.Select(item => item.Key).ToArray();
        var saved = "";
        vm.PinnedExtensionsChanged += value => saved = value;

        vm.SetExtensions(new() { GitRepositories = true, WindowsUpdate = true });

        Assert.Equal(main, vm.NavItems.Select(item => item.Key).ToArray());
        Assert.Equal(["WindowsUpdate", "GitRepositories", .. more], vm.MoreNavItems.Select(item => item.Key).ToArray());

        vm.SetPinned(vm.Item("GitRepositories"), true);

        Assert.Equal("GitRepositories", saved);
        Assert.Equal([.. main, "GitRepositories"], vm.NavItems.Select(item => item.Key).ToArray());
        Assert.Equal(["WindowsUpdate", .. more], vm.MoreNavItems.Select(item => item.Key).ToArray());

        vm.Navigate("WindowsUpdate");
        vm.Navigate("Settings");
        vm.SetExtensions(new());
        vm.NavigateBackCommand.Execute(null);

        Assert.Equal(main, vm.NavItems.Select(item => item.Key).ToArray());
        Assert.Equal(more, vm.MoreNavItems.Select(item => item.Key).ToArray());
        Assert.Equal("Discover", vm.SelectedNav.Key);
    }

    [Fact]
    public void FooterHoldsManagersAndSettingsAndMoreHoldsLanAndLogs()
    {
        using var orchestrator = NewOrchestrator();
        var vm = new MainWindowViewModel(orchestrator);

        Assert.Equal(["Settings", "Managers"], vm.FooterNavItems.Select(item => item.Key).ToArray());
        Assert.Equal(["History", "Lan", "Logs"], vm.MoreNavItems.Select(item => item.Key).ToArray());
    }

    // Atalhos entre páginas (ex.: Configurações > Gerenciadores) precisam alcançar qualquer seção, em qualquer lista.
    [Fact]
    public void EverySectionCanBeOpenedByKey()
    {
        using var orchestrator = NewOrchestrator();
        var vm = new MainWindowViewModel(orchestrator);

        foreach (var section in AllSections(vm))
        {
            vm.Navigate(section.Key);
            Assert.Same(section, vm.SelectedNav);
        }
    }

    [Fact]
    public void FirstPageIsSelectedByDefault()
    {
        using var orchestrator = NewOrchestrator();
        var vm = new MainWindowViewModel(orchestrator);

        Assert.Equal("Descobrir Pacotes", vm.CurrentPageTitle);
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
    public void SidebarIsRailBelow1600AndDocksOnWideWindows()
    {
        using var orchestrator = NewOrchestrator();
        var vm = new MainWindowViewModel(orchestrator);

        Assert.False(vm.SidebarLabelsVisible);
        Assert.Equal(64, vm.SidebarWidth);

        vm.ToggleSidebarCommand.Execute(null);
        Assert.True(vm.OverlayActive);
        Assert.Equal(64, vm.SidebarWidth);

        vm.SelectNav(vm.NavItems[1]);
        Assert.False(vm.OverlayActive);
        Assert.True(vm.CanGoBack);
        vm.NavigateBackCommand.Execute(null);
        Assert.Equal("Discover", vm.SelectedNav.Key);
        Assert.False(vm.CanGoBack);

        vm.WindowWidth = 1700;
        Assert.True(vm.SidebarLabelsVisible);
        Assert.Equal(250, vm.SidebarWidth);
    }
}
