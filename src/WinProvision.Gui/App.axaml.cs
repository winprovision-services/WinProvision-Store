// Inicialização inspirada em UniGetUI.Avalonia.App — Copyright (c) 2025 Martí Climent — MIT License.
// Reescrita mínima (sem serviços do UniGetUI.Core). Ver THIRD-PARTY-NOTICES.md (BLOCO-31).
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using WinProvision.Gui.Shared.Styles;
using WinProvision.Gui.Shell;
using WinProvision.Orchestration;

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
            // Os provedores são registrados na raiz de composição a partir do BLOCO-32. Até lá, o histórico
            // vazio mantém a barra de operações ligada ao motor sem executar nenhuma operação.
            var orchestrator = new MultiProviderOrchestrator(new ProviderRegistry());
            _orchestrator = orchestrator;
            var viewModel = new MainWindowViewModel(orchestrator);

            var window = new MainWindow { DataContext = viewModel };

            // Backdrop Mica no Windows 11: as superfícies translúcidas do WindowsMicaStyles precisam dele.
            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
                window.TransparencyLevelHint = [WindowTransparencyLevel.Mica];

            desktop.MainWindow = window;
            desktop.ShutdownRequested += (_, _) => orchestrator.Dispose();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
