using Avalonia.Styling;
using WinProvision.Contracts.Settings;
using WinProvision.Gui.Features.Settings;
using WinProvision.Gui.Shell;
using WinProvision.Orchestration;
using WinProvision.Platform.Settings;
using Xunit;

namespace WinProvision.Gui.Tests;

/// <summary>BLOCO-109: tema, fonte do sistema e modo do menu de navegação.</summary>
public sealed class InterfacePreferencesTests
{
    [Theory]
    [InlineData("light", "Light")]
    [InlineData("dark", "Dark")]
    [InlineData("auto", "Default")]
    [InlineData("qualquer", "Default")]
    public void ThemeValueMapsToVariant(string value, string expected) =>
        Assert.Equal(expected, InterfaceAppearance.ThemeVariantFor(value).Key.ToString());

    [Fact]
    public void LightAndDarkAreDistinctVariants()
    {
        Assert.Equal(ThemeVariant.Light, InterfaceAppearance.ThemeVariantFor("light"));
        Assert.Equal(ThemeVariant.Dark, InterfaceAppearance.ThemeVariantFor("dark"));
        Assert.Equal(ThemeVariant.Default, InterfaceAppearance.ThemeVariantFor("auto"));
    }

    [Theory]
    [InlineData("auto", 1700, true)]
    [InlineData("auto", 1200, false)]
    [InlineData("docked", 1000, true)]
    [InlineData("docked", 700, false)]
    [InlineData("overlay", 2400, false)]
    public void NavigationModeDecidesDocking(string mode, double width, bool docked) =>
        Assert.Equal(docked, MainWindowViewModel.IsDockedAt(width, mode));

    [Fact]
    public void ChangingNavModeReanchorsTheMenu()
    {
        using var orchestrator = new MultiProviderOrchestrator(new ProviderRegistry());
        var vm = new MainWindowViewModel(orchestrator) { WindowWidth = 1200 };
        Assert.False(vm.IsDocked);

        vm.NavMenuMode = "docked";
        Assert.True(vm.IsDocked);
        Assert.True(vm.IsNavExpanded);
        Assert.True(vm.SidebarLabelsVisible);

        vm.WindowWidth = 2000;
        vm.NavMenuMode = "overlay";
        Assert.False(vm.IsDocked);
        Assert.False(vm.IsNavExpanded);
    }

    [Fact]
    public void SettingsChoiceShowsItsLabel() =>
        Assert.Equal("Claro", new SettingsChoice("light", "Claro").ToString());

    [Fact]
    public void CatalogAcceptsInterfaceKeysAndRejectsBadValues()
    {
        var settings = new AppSettings();
        Assert.Equal("auto", settings.Interface.Theme);
        Assert.False(settings.Interface.UseSystemFont);
        Assert.Equal("auto", settings.Interface.NavMenuMode);

        Assert.True(SettingCatalog.TryFind("interface.theme", out var theme));
        Assert.True(SettingCatalog.TryFind("interface.useSystemFont", out var font));
        Assert.True(SettingCatalog.TryFind("interface.navMenuMode", out var nav));

        var applied = SettingCatalog.Apply(settings, theme, "dark").Value!;
        applied = SettingCatalog.Apply(applied, font, "true").Value!;
        applied = SettingCatalog.Apply(applied, nav, "overlay").Value!;
        Assert.Equal(new InterfaceSettings { Theme = "dark", UseSystemFont = true, NavMenuMode = "overlay" }, applied.Interface);

        Assert.False(SettingCatalog.Apply(settings, theme, "azul").IsSuccess);
        Assert.False(SettingCatalog.Apply(settings, nav, "lateral").IsSuccess);
    }
}

/// <summary>BLOCO-111: página inicial e redefinição da ordem do menu.</summary>
public sealed class StartupPageTests
{
    [Theory]
    [InlineData("default", NavKeys.Discover)]
    [InlineData("discover", NavKeys.Discover)]
    [InlineData("updates", NavKeys.Updates)]
    [InlineData("installed", NavKeys.Installed)]
    [InlineData("bundles", NavKeys.Bundles)]
    [InlineData("settings", NavKeys.Settings)]
    [InlineData("desconhecida", NavKeys.Discover)]
    public void StoredValueResolvesToSection(string stored, string expected) =>
        Assert.Equal(expected, MainWindowViewModel.ResolveStartPage(stored));

    [Fact]
    public void OpenStartPageNavigatesOnlyFromTheInitialPage()
    {
        using var orchestrator = new MultiProviderOrchestrator(new ProviderRegistry());
        var vm = new MainWindowViewModel(orchestrator);

        vm.OpenStartPage("installed");
        Assert.Equal(NavKeys.Installed, vm.SelectedNav.Key);

        // Quem já foi para outra página (ex.: abriu uma coleção) não é desviado.
        vm.OpenStartPage("updates");
        Assert.Equal(NavKeys.Installed, vm.SelectedNav.Key);
    }

    [Fact]
    public void CatalogAcceptsStartupPageChoices()
    {
        Assert.True(SettingCatalog.TryFind("interface.startupPage", out var definition));
        Assert.Equal("updates", SettingCatalog.Apply(new AppSettings(), definition, "updates").Value!.Interface.StartupPage);
        Assert.False(SettingCatalog.Apply(new AppSettings(), definition, "catalogo").IsSuccess);
    }
}
