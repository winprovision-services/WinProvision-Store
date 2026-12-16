// Porte adaptado de UniGetUI.Avalonia — Copyright (c) 2025 Martí Climent — MIT License.
// Pilha de navegação de SettingsBasePage. Ver THIRD-PARTY-NOTICES.md (BLOCO-44).
using System.Diagnostics;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using WinProvision.Gui.Features.Settings.Pages;
using WinProvision.Gui.Shared.Controls.Settings;
using WinProvision.Gui.Shell;

namespace WinProvision.Gui.Features.Settings;

/// <summary>Página Configurações. Os dados ficam em <see cref="SettingsViewModel"/>; aqui só a navegação interna.</summary>
public partial class SettingsView : UserControl
{
    private const string Home = "Home";

    private readonly Dictionary<string, UserControl> _pages = [];
    private readonly Stack<string> _history = new();
    private string _current = Home;

    public SettingsView()
    {
        InitializeComponent();
        Frame.PageTransition = new PageSlide(TimeSpan.FromMilliseconds(150), PageSlide.SlideAxis.Horizontal);
        AddHandler(SettingsPageButton.NavigateEvent, OnNavigate);
        BackButton.Click += (_, _) => GoBack();
        RestartButton.Click += (_, _) => Restart();
        DataContextChanged += (_, _) =>
        {
            foreach (var page in _pages.Values)
                page.DataContext = DataContext;
        };
        Show(Home, forward: true);
    }

    /// <summary>"Gerenciadores" é uma página própria do aplicativo: quem hospeda faz a troca.</summary>
    public event Action? ManagersRequested;

    /// <summary>Voltar a partir da página inicial das Configurações.</summary>
    public event Action? BackRequested;

    /// <summary>Volta à página inicial (ao entrar em Configurações, como no UniGetUI).</summary>
    public void Reset()
    {
        _history.Clear();
        if (_current != Home)
            Show(Home, forward: false);
    }

    private void OnNavigate(object? sender, RoutedEventArgs e)
    {
        if (e.Source is not SettingsPageButton { Page.Length: > 0 } button)
            return;

        if (button.Page == NavKeys.Managers)
        {
            ManagersRequested?.Invoke();
            return;
        }

        _history.Push(_current);
        Show(button.Page, forward: true);
    }

    private void GoBack()
    {
        if (_history.TryPop(out var previous))
            Show(previous, forward: false);
        else
            BackRequested?.Invoke();
    }

    private void Show(string name, bool forward)
    {
        if (!_pages.TryGetValue(name, out var page))
        {
            page = Create(name);
            page.DataContext = DataContext;
            _pages[name] = page;
        }

        _current = name;
        Frame.IsTransitionReversed = !forward;
        Frame.Content = page;
        TitleText.Text = Title(name);
    }

    private static UserControl Create(string name) => name switch
    {
        "General" => new GeneralPage(),
        "Interface" => new InterfacePage(),
        "Notifications" => new NotificationsPage(),
        "Administrator" => new AdministratorPage(),
        "Operations" => new OperationsPage(),
        "Updates" => new UpdatesPage(),
        "Scheduler" => new SchedulerPage(),
        "Backup" => new BackupPage(),
        "Internet" => new InternetPage(),
        "Experimental" => new ExperimentalPage(),
        _ => new HomePage(),
    };

    private static string Title(string name) => name switch
    {
        "General" => "Preferências gerais",
        "Interface" => "Preferências da interface",
        "Notifications" => "Preferências de notificações",
        "Administrator" => "Direitos de administrador",
        "Operations" => "Operações de pacotes",
        "Updates" => "Atualização de pacotes",
        "Scheduler" => "Manutenção agendada",
        "Backup" => "Backup de pacotes",
        "Internet" => "Conexão com a Internet",
        "Experimental" => "Configurações experimentais",
        _ => "Configurações do WinProvision Store",
    };

    private static void Restart()
    {
        if (Environment.ProcessPath is not { } path)
            return;

        Process.Start(new ProcessStartInfo(path) { UseShellExecute = false })?.Dispose();
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
    }
}
