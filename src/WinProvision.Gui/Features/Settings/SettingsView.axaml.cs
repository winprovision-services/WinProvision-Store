// Porte adaptado de UniGetUI.Avalonia — Copyright (c) 2025 Martí Climent — MIT License.
// Pilha de navegação de SettingsBasePage. Ver THIRD-PARTY-NOTICES.md (BLOCO-44).
using WinProvision.Platform.Localization;
using WinProvision.Gui.Shared;
using WinProvision.Gui.Shared.Search;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using WinProvision.Gui.Features.Settings.Pages;
using WinProvision.Gui.Shared.Controls.Settings;
using WinProvision.Gui.Shell;

namespace WinProvision.Gui.Features.Settings;

/// <summary>Página Configurações. Os dados ficam em <see cref="SettingsViewModel"/>; aqui só a navegação interna.</summary>
public partial class SettingsView : UserControl
{
    private ViewSearch.Panels? _search;

    public ISearchBoxPage Search => _search ??= new ViewSearch.Panels(Localizer.T("Search settings"),
        () => Current?.SearchPanels ?? []);

    private const string Home = "Home";

    private SettingsLayout? Current => (Frame.Content as ScrollViewer)?.Content as SettingsLayout;

    private readonly Dictionary<string, ScrollViewer> _pages = [];
    private readonly Stack<string> _history = new();
    private string _current = Home;

    public SettingsView()
    {
        InitializeComponent();
        Frame.PageTransition = new PageSlide(TimeSpan.FromMilliseconds(150), PageSlide.SlideAxis.Horizontal);
        AddHandler(SettingsPageButton.NavigateEvent, OnNavigate);
        BackButton.Click += (_, _) => GoBack();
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

    /// <summary>Abre direto uma página de configurações.</summary>
    public void Open(string page)
    {
        _history.Push(_current);
        Show(page, forward: true);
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
            page = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = Create(name),
                DataContext = DataContext,
            };
            _pages[name] = page;
        }

        _current = name;
        Frame.IsTransitionReversed = !forward;
        Frame.Content = page;
        TitleText.Text = Current!.Title;
        _search?.Refresh();
    }

    private static SettingsLayout Create(string name) => name switch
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
        "Extensions" => new ExtensionsPage(),
        "Experimental" => new ExperimentalPage(),
        _ => new HomePage(),
    };
}
