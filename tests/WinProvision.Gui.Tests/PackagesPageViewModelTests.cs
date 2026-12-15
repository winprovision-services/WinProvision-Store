using WinProvision.Contracts.Packages;
using WinProvision.Gui.Shared.Models;
using WinProvision.Gui.Shared.ViewModels;
using Xunit;

namespace WinProvision.Gui.Tests;

/// <summary>BLOCO-32a: VM da página de pacotes (busca, filtro, ordenação, seleção, fontes e carregamento).</summary>
public sealed class PackagesPageViewModelTests
{
    private static PackageRow Row(string provider, string source, string id, string name, string version = "1.0") =>
        new(new PackageIdentity(provider, id, source), name, version);

    private static PackagesPageViewModel NewVm(Func<string, CancellationToken, Task<IReadOnlyList<PackageRow>>>? load = null) =>
        new(new PackagesPageData
        {
            PageName = "SoftwarePages.DiscoverSoftwarePage",
            PageTitle = "Descobrir pacotes",
            IconName = "search",
            LoadRows = load,
        });

    private static readonly PackageRow[] Catalog =
    [
        Row("winget", "winget", "Git.Git", "Git"),
        Row("winget", "winget", "Microsoft.VisualStudioCode", "Visual Studio Code"),
        Row("chocolatey", "community", "git", "Git (choco)"),
        Row("microsoftstore", "msstore", "9NBLGGH4NNS1", "Ubuntu"),
    ];

    private static PackagesPageViewModel LoadedVm()
    {
        var vm = NewVm();
        vm.ReplaceRows(Catalog);
        return vm;
    }

    [Fact]
    public void BothModeMatchesNameOrIdIgnoringCaseAndSpecialCharacters()
    {
        var vm = LoadedVm();

        vm.GlobalQueryText = "visual-studio";
        vm.FilterPackages();

        Assert.Equal(["Microsoft.VisualStudioCode"], vm.FilteredPackages.Select(w => w.Package.Id).ToArray());
    }

    [Fact]
    public void IdModeOnlyMatchesIdentifiers()
    {
        var vm = LoadedVm();

        vm.SearchMode = SearchMode.Id;
        vm.GlobalQueryText = "Visual";
        vm.FilterPackages();

        Assert.Equal(["Microsoft.VisualStudioCode"], vm.FilteredPackages.Select(w => w.Package.Id).ToArray());
    }

    [Fact]
    public void ExactModeRequiresFullNameOrId()
    {
        var vm = LoadedVm();

        vm.SearchMode = SearchMode.Exact;
        vm.GlobalQueryText = "git";
        vm.FilterPackages();

        // "Git" (nome) e "git" (id do Chocolatey); "Git (choco)" não é exato.
        Assert.Equal(2, vm.FilteredPackages.Count);
    }

    [Fact]
    public void SortByNameDescendingReversesOrder()
    {
        var vm = LoadedVm();
        var ascending = vm.FilteredPackages.Select(w => w.Package.RowKey).ToList();

        vm.SortAscending = false;

        Assert.Equal(ascending.AsEnumerable().Reverse(), vm.FilteredPackages.Select(w => w.Package.RowKey));
    }

    [Fact]
    public void SelectAllMarksEveryVisibleRowAndSelectionStateFollowsRows()
    {
        var vm = LoadedVm();

        vm.AllPackagesChecked = true;
        Assert.Equal(4, vm.FilteredPackages.GetCheckedPackages().Count);
        Assert.True(vm.AllPackagesChecked);

        vm.FilteredPackages.First().IsChecked = false;

        Assert.Null(vm.AllPackagesChecked);
    }

    [Fact]
    public void UnselectingASourceHidesItsRows()
    {
        var vm = LoadedVm();
        var chocolatey = vm.SourceNodes.Single(n => n.PackageName == "chocolatey");

        chocolatey.Children.Single().IsSelected = false;

        Assert.DoesNotContain(vm.FilteredPackages, w => w.Package.Source.ProviderId == "chocolatey");
        Assert.Equal(3, vm.FilteredPackages.Count);
    }

    [Fact]
    public void SourceSelectionSurvivesReplacingRows()
    {
        var vm = LoadedVm();
        vm.SourceNodes.Single(n => n.PackageName == "microsoftstore").Children.Single().IsSelected = false;

        vm.ReplaceRows(Catalog);

        var store = vm.SourceNodes.Single(n => n.PackageName == "microsoftstore").Children.Single();
        Assert.False(store.IsSelected);
        Assert.DoesNotContain(vm.FilteredPackages, w => w.Package.Source.ProviderId == "microsoftstore");
    }

    [Fact]
    public void ReplacingRowsKeepsCheckedRowsAndDropsDuplicates()
    {
        var vm = LoadedVm();
        vm.FilteredPackages.Single(w => w.Package.Id == "Git.Git").IsChecked = true;

        vm.ReplaceRows([.. Catalog, Catalog[0]]);

        Assert.Equal(4, vm.FilteredPackages.Count);
        Assert.True(vm.FilteredPackages.Single(w => w.Package.Id == "Git.Git").IsChecked);
    }

    [Fact]
    public async Task SubmitSearchSendsQueryToLoaderAndShowsLoadedRows()
    {
        string? received = null;
        var vm = NewVm((query, _) =>
        {
            received = query;
            return Task.FromResult<IReadOnlyList<PackageRow>>(Catalog);
        });
        vm.MegaQueryText = "  git  ";

        vm.SubmitSearch();
        await vm.ReloadAsync();

        Assert.Equal("git", received);
        // "Git" (winget) e "Git (choco)" (Chocolatey) batem; Visual Studio Code e Ubuntu não.
        Assert.Equal(2, vm.FilteredPackages.Count);
        Assert.False(vm.IsLoading);
    }

    [Fact]
    public async Task LoaderFailureLeavesAnErrorStateInsteadOfThrowing()
    {
        var vm = NewVm((_, _) => throw new InvalidOperationException("boom"));

        await vm.ReloadAsync();

        Assert.Empty(vm.FilteredPackages);
        Assert.True(vm.BackgroundTextVisible);
        Assert.Equal("Não foi possível carregar os pacotes", vm.BackgroundText);
        Assert.False(vm.IsLoading);
    }

    [Fact]
    public void SubtitleHighlightsNumbers()
    {
        var vm = LoadedVm();

        Assert.Equal("4 pacotes", vm.Subtitle);
        Assert.Contains(vm.SubtitleSegments, s => s.IsNumber && s.Text == "4");
    }

    [Fact]
    public void ToggleSortSwitchesDirectionOnSameColumn()
    {
        var vm = LoadedVm();

        vm.ToggleSort(0);
        Assert.False(vm.SortAscending);

        vm.ToggleSort(1);
        Assert.Equal(1, vm.SortFieldIndex);
        Assert.True(vm.SortAscending);
        Assert.Equal(ObservablePackageCollection.Sorter.Id, vm.FilteredPackages.CurrentSorter);
    }

    [Fact]
    public void EmptyFilterSelectsAndDeselectsEveryRow()
    {
        var vm = LoadedVm();

        vm.ClearSourceSelection();
        Assert.Empty(vm.FilteredPackages);
        Assert.True(vm.BackgroundTextVisible);

        vm.SelectAllSources();
        Assert.Equal(4, vm.FilteredPackages.Count);
    }
}
