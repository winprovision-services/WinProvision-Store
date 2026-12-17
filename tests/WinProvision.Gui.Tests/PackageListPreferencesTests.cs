using WinProvision.Contracts.Packages;
using WinProvision.Contracts.Settings;
using WinProvision.Gui.Shared.Models;
using WinProvision.Gui.Shared.ViewModels;
using WinProvision.Gui.Shell;
using WinProvision.Platform.Icons;
using WinProvision.Platform.Settings;
using Xunit;

namespace WinProvision.Gui.Tests;

/// <summary>BLOCO-110: ícones, ilustrações, cache de ícones e seleção padrão das atualizações.</summary>
public sealed class PackageListPreferencesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wp-b110-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private static PackageRow Row(string id) => new(new PackageIdentity("winget", id, "winget"), id, "1.0");

    private static PackagesPageViewModel NewVm(Func<bool>? defaultChecked = null) =>
        new(new PackagesPageData { PageName = "SoftwarePages.UpdateSoftwarePage", PageTitle = "Atualizações", IconName = "update" })
        {
            DefaultChecked = defaultChecked,
        };

    [Fact]
    public void DefaultsMatchUniGetUi()
    {
        var settings = new InterfaceSettings();
        Assert.True(settings.ShowIcons);
        Assert.True(settings.ShowIllustrations);
        Assert.True(settings.SelectUpdatesByDefault);
        Assert.Same(InterfacePreferences.Current, InterfacePreferences.Current);
    }

    [Fact]
    public void CatalogAcceptsListKeys()
    {
        foreach (var key in new[] { "interface.showIcons", "interface.showIllustrations", "interface.selectUpdatesByDefault" })
        {
            Assert.True(SettingCatalog.TryFind(key, out var definition));
            var off = SettingCatalog.Apply(new AppSettings(), definition, "false").Value!;
            Assert.Equal("false", SettingCatalog.Read(off, definition));
            Assert.False(SettingCatalog.Apply(off, definition, "talvez").IsSuccess);
        }
    }

    [Fact]
    public async Task ClearRemovesEveryEntryAndReportsFreedBytes()
    {
        var cache = new BoundedIconCache(_root);
        await cache.StoreAsync("a", new MemoryStream(new byte[100]));
        await cache.StoreAsync("b", new MemoryStream(new byte[50]));
        Assert.Equal(150, cache.TotalBytes);

        Assert.Equal(150, cache.Clear());

        Assert.Equal(0, cache.TotalBytes);
        Assert.Equal(0, cache.EntryCount);
        Assert.Null(cache.TryGetPath("a"));
        Assert.Empty(Directory.GetFiles(_root, "*.icon"));
        Assert.Equal(0, cache.Clear());
    }

    [Fact]
    public void NewRowsAreCheckedWhenTheDefaultIsOn()
    {
        var vm = NewVm(() => true);
        vm.ReplaceRows([Row("a"), Row("b")]);

        Assert.All(vm.FilteredPackages, wrapper => Assert.True(wrapper.IsChecked));
    }

    [Fact]
    public void NewRowsStayUncheckedWhenTheDefaultIsOff()
    {
        var vm = NewVm(() => false);
        vm.ReplaceRows([Row("a"), Row("b")]);

        Assert.All(vm.FilteredPackages, wrapper => Assert.False(wrapper.IsChecked));
    }

    [Fact]
    public void ReloadKeepsWhatTheUserUncheckedAndChecksOnlyNewRows()
    {
        var vm = NewVm(() => true);
        vm.ReplaceRows([Row("a"), Row("b")]);
        vm.FilteredPackages.First(wrapper => wrapper.Package.Id == "b").IsChecked = false;

        vm.ReplaceRows([Row("a"), Row("b"), Row("c")]);

        var state = vm.FilteredPackages.ToDictionary(wrapper => wrapper.Package.Id, wrapper => wrapper.IsChecked);
        Assert.True(state["a"]);
        Assert.False(state["b"]);
        Assert.True(state["c"]);
    }
}
