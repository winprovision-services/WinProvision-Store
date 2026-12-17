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
        [.. vm.NavItems, .. vm.FooterNavItems, .. vm.MoreNavItems, .. vm.ToolItems];

    [Fact]
    public void NavigationExposesEveryPlannedPageInSidebarOrder()
    {
        using var orchestrator = NewOrchestrator();
        var vm = new MainWindowViewModel(orchestrator);

        Assert.Equal(
            ["Discover", "Updates", "Installed", "Bundles", "Settings", "Managers", "More", "History", "Logs"],
            AllSections(vm).Select(item => item.Key).ToArray());

        Assert.Equal(
            ["BLOCO-32", "BLOCO-33", "BLOCO-33", "BLOCO-34", "BLOCO-36", "BLOCO-35", "BLOCO-67", "BLOCO-38", "BLOCO-35"],
            AllSections(vm).Select(item => item.PlannedBlock).ToArray());
    }

    [Fact]
    public void EnabledExtensionsGoToMoreUntilPinned()
    {
        using var orchestrator = NewOrchestrator();
        var vm = new MainWindowViewModel(orchestrator);
        var main = vm.NavItems.Select(item => item.Key).ToArray();
        var more = vm.MoreNavItems.Select(item => item.Key).ToArray();
        WinProvision.Contracts.Settings.NavigationSettings? saved = null;
        vm.NavigationLayoutChanged += value => saved = value;

        vm.SetExtensions(new() { GitRepositories = true, WindowsUpdate = true });
        Assert.DoesNotContain(vm.NavItems.Concat(vm.MoreNavItems), item => item.Key == "Provisioning");

        Assert.Equal(main, vm.NavItems.Select(item => item.Key).ToArray());
        Assert.Equal(["WindowsUpdate", "GitRepositories", .. more], vm.MoreNavItems.Select(item => item.Key).ToArray());

        vm.PinPageToSidebar(vm.Item("GitRepositories"));

        Assert.DoesNotContain("GitRepositories", saved!.More);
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
    public void FooterEndsWithMoreAndLanIsAnExtension()
    {
        using var orchestrator = NewOrchestrator();
        var vm = new MainWindowViewModel(orchestrator);

        Assert.Equal(["Settings", "Managers", "More"], vm.FooterNavItems.Select(item => item.Key).ToArray());
        Assert.Empty(vm.MoreNavItems);
        vm.SetExtensions(new() { Lan = true });
        Assert.Equal(["Lan"], vm.MoreNavItems.Select(item => item.Key).ToArray());
        Assert.Equal(["History", "Logs"], vm.ToolItems.Select(item => item.Key).ToArray());

        vm.Navigate("Logs");
        Assert.Same(vm.MoreItem, vm.SidebarSelection);
    }

    [Fact]
    public void PagesCanBeMovedReorderedRestoredAndReset()
    {
        using var orchestrator = NewOrchestrator();
        var vm = new MainWindowViewModel(orchestrator);
        WinProvision.Contracts.Settings.NavigationSettings? saved = null;
        vm.NavigationLayoutChanged += value => saved = value;
        vm.SetExtensions(new() { Lan = true });

        vm.MovePageToMore(vm.Item("Updates"), 0);
        vm.ReorderNavigationPages([.. vm.NavItems.Reverse()]);
        vm.SetUpdatesCount(3);

        Assert.Equal(["Bundles", "Installed", "Discover"], vm.NavItems.Select(item => item.Key).ToArray());
        Assert.Equal(["Updates", "Lan"], vm.MoreNavItems.Select(item => item.Key).ToArray());
        Assert.True(vm.MoreItem.HasBadge);

        var other = new MainWindowViewModel(orchestrator);
        other.SetExtensions(new() { Lan = true });
        other.RestoreNavigation(saved!);
        Assert.Equal(vm.NavItems.Select(item => item.Key), other.NavItems.Select(item => item.Key));
        Assert.Equal(["Updates", "Lan"], other.MoreNavItems.Select(item => item.Key).ToArray());

        vm.PinPageToSidebar(vm.Item("Updates"), 1);
        Assert.Equal(["Bundles", "Updates", "Installed", "Discover"], vm.NavItems.Select(item => item.Key).ToArray());

        vm.ResetNavigationPages();
        Assert.Equal(["Discover", "Updates", "Installed", "Bundles"], vm.NavItems.Select(item => item.Key).ToArray());
        Assert.DoesNotContain(vm.MoreNavItems, item => item.Key == "Updates");
    }

    [Fact]
    public void LegacyPinnedExtensionsStayInTheSidebar()
    {
        using var orchestrator = NewOrchestrator();
        var vm = new MainWindowViewModel(orchestrator);

        vm.RestoreNavigation(new(), "Drivers");
        vm.SetExtensions(new() { Drivers = true });

        Assert.Equal("Drivers", vm.NavItems[^1].Key);
        Assert.DoesNotContain(vm.MoreNavItems, item => item.Key == "Drivers");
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
