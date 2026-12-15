// Inicialização inspirada em UniGetUI.Avalonia.App — Copyright (c) 2025 Martí Climent — MIT License.
// Reescrita mínima (sem serviços do UniGetUI.Core). Ver THIRD-PARTY-NOTICES.md (BLOCO-31).
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using WinProvision.Gui.Features.Bundles;
using WinProvision.Gui.Features.Discover;
using WinProvision.Gui.Features.Installed;
using WinProvision.Gui.Features.Updates;
using WinProvision.Gui.Shared;
using WinProvision.Gui.Shared.Styles;
using WinProvision.Gui.Shell;
using WinProvision.Orchestration;
using WinProvision.Platform.Icons;

namespace WinProvision.Gui;

public partial class App : Application
{
    private MultiProviderOrchestrator? _orchestrator;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        Styles.Add(new ScrollBarStyles());

        // Mica (Windows 11) substitui as superfícies sólidas do Styles.Common.axaml.
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
            Resources.MergedDictionaries.Add(new WindowsMicaStyles());

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Raiz de composição da GUI: provedores reais (WinGet, Store, Chocolatey), cache de ícones e a página
            // Descobrir, todos ligados ao MultiProviderOrchestrator. Os provedores só são criados na primeira busca.
            var orchestrator = new MultiProviderOrchestrator(DefaultProviderRegistry.Create(AppContext.BaseDirectory));
            _orchestrator = orchestrator;
            var iconCache = new BoundedIconCache(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinProvision", "icons"));
            var discover = new DiscoverSoftwarePage(new DiscoverPackagesService(orchestrator, iconCache));

            // Atualizações (BLOCO-33): ignorar uma versão grava em ignored-updates.json, ao lado do cache de ícones.
            var appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinProvision");
            var ignoredUpdates = new IgnoredUpdatesStore(Path.Combine(appData, "ignored-updates.json"));
            var updates = new UpdatesSoftwarePage(new UpdatesPackagesService(orchestrator, ignoredUpdates, iconCache));
            var installed = new InstalledSoftwarePage(new InstalledPackagesService(orchestrator, iconCache));

            var viewModel = new MainWindowViewModel(orchestrator, discover);

            // Badge de atualizações e carregamento da página ao entrar nela.
            updates.UpdatesCountChanged += viewModel.SetUpdatesCount;
            viewModel.NavigationChanged += item =>
            {
                if (item.Key == "Updates")
                    updates.OnEnter();
                else if (item.Key == "Installed")
                    installed.OnEnter();
            };

            // Coleções (BLOCO-34): abrir, salvar e instalar em lote pelo orquestrador.
            var bundles = new BundlesSoftwarePage(new BundlesService(orchestrator));

            var window = new MainWindow(discover, updates, installed, bundles) { DataContext = viewModel };

            // Backdrop Mica no Windows 11: as superfícies translúcidas do WindowsMicaStyles precisam dele.
            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
                window.TransparencyLevelHint = [WindowTransparencyLevel.Mica];

            desktop.MainWindow = window;
            desktop.ShutdownRequested += (_, _) => orchestrator.Dispose();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
