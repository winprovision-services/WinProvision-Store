using WinProvision.Contracts.Packages;
using WinProvision.Gui.Shared.Models;
using WinProvision.Gui.Shared.ViewModels;
using Xunit;

namespace WinProvision.Gui.Tests;

/// <summary>BLOCO-32b: comandos e modos de visualização que o XAML portado do AbstractPackagesPage liga à VM.</summary>
public sealed class PackagesPageCommandsTests
{
    private static PackagesPageViewModel NewVm() =>
        new(new PackagesPageData
        {
            PageName = "SoftwarePages.DiscoverSoftwarePage",
            PageTitle = "Descobrir pacotes",
            IconName = "search",
        });

    [Fact]
    public void ViewModeIndexMapsListGridAndIcons()
    {
        var vm = NewVm();
        Assert.True(vm.IsListViewMode);
        Assert.Equal(0, vm.ViewModeIndex);

        vm.ViewModeIndex = 1;
        Assert.True(vm.IsGridViewMode);
        Assert.False(vm.IsListViewMode);

        vm.ViewModeIndex = 2;
        Assert.True(vm.IsIconsViewMode);
        Assert.Equal(2, vm.ViewModeIndex);
    }

    [Fact]
    public void SortCommandsSetTheSortFieldAndKeepDirection()
    {
        var vm = NewVm();
        vm.SortByVersionCommand.Execute(null);
        Assert.Equal(2, vm.SortFieldIndex);

        vm.SetSortDescendingCommand.Execute(null);
        Assert.False(vm.SortAscending);

        vm.SortByPriceCommand.Execute(null);
        Assert.Equal(8, vm.SortFieldIndex);
        Assert.False(vm.SortAscending);

        vm.SetSortAscendingCommand.Execute(null);
        Assert.True(vm.SortAscending);
    }

    [Fact]
    public void GoToParentPageCommandRaisesParentPageRequested()
    {
        var vm = NewVm();
        int raised = 0;
        vm.ParentPageRequested += () => raised++;

        vm.GoToParentPageCommand.Execute(null);

        Assert.Equal(1, raised);
    }

    [Fact]
    public void SourceCommandsSelectAndClearSources()
    {
        var vm = NewVm();
        vm.ReplaceRows([PackageRow.FromSearch(new PackageSearchResult(
            new PackageIdentity("winget", "Git.Git", "winget"), "Git", "2.45"))]);

        vm.SelectAllSources_CmdCommand.Execute(null);
        Assert.Single(vm.FilteredPackages);

        vm.ClearSourceSelection_CmdCommand.Execute(null);
        Assert.Empty(vm.FilteredPackages);
    }
}
