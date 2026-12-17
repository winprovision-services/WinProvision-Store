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

/// <summary>BLOCO-112: renderização por software sem GPU.</summary>
public sealed class RenderingPolicyTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "wp-b112-" + Guid.NewGuid().ToString("N"));

    public RenderingPolicyTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    public void SoftwareOnlyWithoutGpuAndWithPreferenceOn(bool auto, bool gpu, bool expected) =>
        Assert.Equal(expected, RenderingPolicy.ShouldUseSoftware(auto, gpu));

    [Fact]
    public void PreferenceDefaultsToOnWhenFileIsMissingBrokenOrWithoutTheKey()
    {
        Assert.True(RenderingPolicy.ReadAutoPreference(Path.Combine(_dir, "nao-existe.json")));

        var broken = Path.Combine(_dir, "quebrado.json");
        File.WriteAllText(broken, "{ não é json");
        Assert.True(RenderingPolicy.ReadAutoPreference(broken));

        var empty = Path.Combine(_dir, "vazio.json");
        File.WriteAllText(empty, "{\"interface\":{\"theme\":\"dark\"}}");
        Assert.True(RenderingPolicy.ReadAutoPreference(empty));
    }

    [Fact]
    public void PreferenceReadsWhatTheSettingsStoreWrites()
    {
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "{\"interface\":{\"autoSoftwareRendering\":false}}");
        Assert.False(RenderingPolicy.ReadAutoPreference(path));

        File.WriteAllText(path, "{\"interface\":{\"autoSoftwareRendering\":true}}");
        Assert.True(RenderingPolicy.ReadAutoPreference(path));
    }

    [Fact]
    public async Task SettingsStoreWritesTheKeyTheStartupReaderExpects()
    {
        var path = Path.Combine(_dir, "gravado.json");
        var store = new JsonSettingsStore(path);
        var settings = new AppSettings();
        settings.Interface.AutoSoftwareRendering = false;

        Assert.True((await store.SaveAsync(settings)).IsSuccess);

        Assert.False(RenderingPolicy.ReadAutoPreference(path));
    }
}

/// <summary>BLOCO-113: segundo plano, bandeja e instância única.</summary>
public sealed class BackgroundModeTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "wp-b113-" + Guid.NewGuid().ToString("N"));

    public BackgroundModeTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    public void TrayIconNeedsBackgroundModeAndThePreference(bool keep, bool show, bool visible) =>
        Assert.Equal(visible, BackgroundMode.TrayIconVisible(keep, show));

    [Theory]
    [InlineData(true, false, Avalonia.Controls.WindowCloseReason.WindowClosing, true)]
    [InlineData(true, true, Avalonia.Controls.WindowCloseReason.WindowClosing, false)]
    [InlineData(false, false, Avalonia.Controls.WindowCloseReason.WindowClosing, false)]
    [InlineData(true, false, Avalonia.Controls.WindowCloseReason.ApplicationShutdown, false)]
    [InlineData(true, false, Avalonia.Controls.WindowCloseReason.OSShutdown, false)]
    [InlineData(true, false, Avalonia.Controls.WindowCloseReason.OwnerWindowClosing, false)]
    public void ClosingHidesOnlyWhenTheUserClosedAndTheModeIsOn(
        bool keep, bool quit, Avalonia.Controls.WindowCloseReason reason, bool hides) =>
        Assert.Equal(hides, BackgroundMode.ShouldHideOnClose(keep, quit, reason));

    [Fact]
    public void WarningsFollowTheState()
    {
        Assert.NotNull(BackgroundMode.KeepRunningWarning(false));
        Assert.Null(BackgroundMode.KeepRunningWarning(true));
        Assert.NotNull(BackgroundMode.TrayIconWarning(true, false));
        Assert.Null(BackgroundMode.TrayIconWarning(true, true));
        Assert.Null(BackgroundMode.TrayIconWarning(false, false));
    }

    [Fact]
    public async Task StartupReaderSeesWhatTheSettingsStoreWrites()
    {
        var path = Path.Combine(_dir, "settings.json");
        Assert.False(BackgroundMode.ReadBool(path, "interface", "keepRunningInBackground", false));

        var settings = new AppSettings();
        settings.Interface.KeepRunningInBackground = true;
        Assert.True((await new JsonSettingsStore(path).SaveAsync(settings)).IsSuccess);

        Assert.True(BackgroundMode.ReadBool(path, "interface", "keepRunningInBackground", false));
    }

    [Fact]
    public void SecondInstanceIsRefusedAndSignalsTheFirst()
    {
        using var first = new SingleInstance();
        if (!first.TryAcquire())
            return; // Já há um WinProvision Store aberto nesta sessão: não dá para testar sem interferir.

        using var shown = new ManualResetEventSlim();
        first.ListenForShow(shown.Set);

        using var second = new SingleInstance();
        Assert.False(second.TryAcquire());
        Assert.True(shown.Wait(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void CatalogAcceptsBackgroundKeys()
    {
        Assert.True(SettingCatalog.TryFind("interface.keepRunningInBackground", out var keep));
        Assert.True(SettingCatalog.TryFind("interface.showTrayIcon", out var tray));
        var applied = SettingCatalog.Apply(new AppSettings(), keep, "true").Value!;
        Assert.True(applied.Interface.KeepRunningInBackground);
        Assert.True(applied.Interface.ShowTrayIcon);
        Assert.False(SettingCatalog.Apply(applied, tray, "false").Value!.Interface.ShowTrayIcon);
        Assert.False(new AppSettings().Interface.KeepRunningInBackground);
    }
}
