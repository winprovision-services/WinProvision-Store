using WinProvision.Contracts.Packages;
using WinProvision.Gui.Shared.Models;
using WinProvision.Gui.Shared.ViewModels;
using WinProvision.Orchestration;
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
        var chocolatey = vm.SourceNodes.Single(n => n.SelectionKey == "provider:chocolatey");

        chocolatey.Children.Single().IsSelected = false;

        Assert.DoesNotContain(vm.FilteredPackages, w => w.Package.Source.ProviderId == "chocolatey");
        Assert.Equal(3, vm.FilteredPackages.Count);
    }

    [Fact]
    public void WinGetMsstoreStartsUncheckedWhenTheStoreProviderHasResultsAndTheUserCanCheckIt()
    {
        var vm = NewVm();
        PackageRow[] rows =
        [
            Row("winget", "msstore", "9PLM9XGG6VKS", "ChatGPT"),
            Row("winget", "winget", "OpenAI.ChatGPT", "ChatGPT"),
            Row(ProviderIds.MicrosoftStore, ProviderIds.MicrosoftStore, "9PLM9XGG6VKS", "ChatGPT"),
        ];

        vm.ReplaceRows(rows.Take(2).ToList()); // o WinGet responde primeiro: sem Store, msstore fica marcado
        Assert.Equal(2, vm.FilteredPackages.Count);

        vm.ReplaceRows(rows);
        var msstore = vm.SourceNodes.Single(n => n.SelectionKey == "provider:winget").Children.Single(c => c.Source == "msstore");
        Assert.False(msstore.IsSelected);
        Assert.True(vm.SourceNodes.Single(n => n.SelectionKey == "provider:winget").IsSelected); // o WinGet fica marcado mesmo com msstore desmarcada
        Assert.Equal(2, vm.FilteredPackages.Count);

        msstore.IsSelected = true;
        Assert.Equal(3, vm.FilteredPackages.Count);

        vm.ReplaceRows(rows); // a escolha do usuário é mantida
        Assert.Equal(3, vm.FilteredPackages.Count);
    }

    [Fact]
    public void SingleSourceNamedAfterItsProviderIsOneSelectableItem()
    {
        var vm = LoadedVm();

        // winget/winget: a fonte tem o mesmo nome do provedor, então o próprio nó é o filtro (sem subitem repetido).
        var winget = vm.SourceNodes.Single(n => n.SelectionKey == "winget|winget");
        Assert.Empty(winget.Children);

        winget.IsSelected = false;

        Assert.DoesNotContain(vm.FilteredPackages, w => w.Package.Source.ProviderId == "winget");
    }

    [Fact]
    public void SubtitleReportsFoundMatchingAndSelectedLikeUniGetUI()
    {
        var vm = LoadedVm();
        Assert.Equal("4 pacotes foram encontrados, dos quais 4 correspondem aos filtros aplicados. (0 selecionado(s))",
            vm.Subtitle);

        vm.GlobalQueryText = "git";
        vm.FilterPackages();
        vm.FilteredPackages.First().IsChecked = true;
        vm.FilterPackages();

        Assert.Equal("4 pacotes foram encontrados, dos quais 2 correspondem aos filtros aplicados. (1 selecionado(s))",
            vm.Subtitle);
    }

    [Theory]
    [InlineData(ProviderIds.WinGet, "WinGet")]
    [InlineData(ProviderIds.MicrosoftStore, "Microsoft Store")]
    [InlineData(ProviderIds.Chocolatey, "Chocolatey")]
    public void ProviderNamesAreReadableInsteadOfInternalIds(string providerId, string expected) =>
        Assert.Equal(expected, ProviderDisplayNames.For(providerId));

    [Fact]
    public void GroupedSourcesStartCollapsedAndKeepExpansionAcrossReloads()
    {
        var vm = LoadedVm();
        var group = vm.SourceNodes.Single(n => n.SelectionKey == "provider:chocolatey");
        Assert.False(group.IsExpanded);

        group.IsExpanded = true;
        vm.ReplaceRows(Catalog);

        Assert.True(vm.SourceNodes.Single(n => n.SelectionKey == "provider:chocolatey").IsExpanded);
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

        Assert.StartsWith("4 pacotes foram encontrados, dos quais 4", vm.Subtitle, StringComparison.Ordinal);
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
