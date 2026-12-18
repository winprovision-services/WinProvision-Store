// Inspirado em UniGetUI.Avalonia.Infrastructure.TrayService e MainWindow.ShowFromTray/QuitApplication —
// Copyright (c) 2025 Martí Climent — MIT License. Reescrito para o shell do WinProvision.
using WinProvision.Platform.Localization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;

namespace WinProvision.Gui.Shell;

/// <summary>Liga a janela principal ao ícone de bandeja e ao modo "manter em execução ao fechar".</summary>
public sealed class BackgroundHost : IDisposable
{
    private readonly Window _window;
    private readonly Action<string> _navigate;
    private readonly TrayIcon _tray;
    private bool _keepRunning;
    private bool _showTrayIcon = true;
    private bool _quitRequested;

    public BackgroundHost(Window window, Action<string> navigate)
    {
        _window = window;
        _navigate = navigate;
        _tray = new TrayIcon { ToolTipText = "WinProvision Store", Menu = BuildMenu(), IsVisible = false };
        _tray.Clicked += (_, _) => Dispatcher.UIThread.Post(ShowFromTray);
        try
        {
            using var stream = AssetLoader.Open(new Uri("avares://WinProvision.Gui/Assets/winprovision.ico"));
            _tray.Icon = new WindowIcon(stream);
        }
        catch (Exception ex) when (ex is FileNotFoundException or InvalidOperationException)
        {
            // Sem o recurso, o ícone fica em branco; o modo segue funcionando.
        }

        if (Application.Current is { } app)
        {
            var icons = TrayIcon.GetIcons(app) ?? [];
            icons.Add(_tray);
            TrayIcon.SetIcons(app, icons);
        }

        window.Closing += OnClosing;
    }

    public bool KeepRunning => _keepRunning;

    /// <summary>Aplica as preferências; o ícone aparece ou some na hora.</summary>
    public void Configure(bool keepRunning, bool showTrayIcon)
    {
        _keepRunning = keepRunning;
        _showTrayIcon = showTrayIcon;
        _tray.IsVisible = BackgroundMode.TrayIconVisible(keepRunning, showTrayIcon);
    }

    public void SetUpdatesCount(int count) =>
        _tray.ToolTipText = count switch
        {
            0 => "WinProvision Store",
            1 => Localizer.T("1 update available - WinProvision Store"),
            _ => string.Format(Localizer.T("{0} updates available - WinProvision Store"), count),
        };

    public void ShowFromTray()
    {
        if (!_window.IsVisible)
            _window.Show();
        if (_window.WindowState == WindowState.Minimized)
            _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    /// <summary>Sai de verdade, mesmo com o modo segundo plano ligado. As confirmações de fechamento continuam valendo.</summary>
    public void Quit()
    {
        _quitRequested = true;
        // A marca fica até o processo sair: se uma confirmação (coleção com alterações) adiar o fechamento, o
        // segundo Close() — já confirmado — precisa passar em vez de ser escondido.
        _window.Close();
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (!BackgroundMode.ShouldHideOnClose(_keepRunning, _quitRequested, e.CloseReason))
            return;

        e.Cancel = true;
        _window.Hide();
    }

    private NativeMenu BuildMenu()
    {
        var menu = new NativeMenu();
        void Add(string header, Action action)
        {
            var item = new NativeMenuItem(header);
            item.Click += (_, _) => Dispatcher.UIThread.Post(action);
            menu.Add(item);
        }

        Add(Localizer.T("Go to Discover"), () => { _navigate(NavKeys.Discover); ShowFromTray(); });
        Add(Localizer.T("Go to available updates"), () => { _navigate(NavKeys.Updates); ShowFromTray(); });
        Add(Localizer.T("Go to installed packages"), () => { _navigate(NavKeys.Installed); ShowFromTray(); });
        menu.Add(new NativeMenuItemSeparator());
        Add(Localizer.T("Show WinProvision Store"), ShowFromTray);
        Add(Localizer.T("Exit"), Quit);
        return menu;
    }

    public void Dispose()
    {
        _window.Closing -= OnClosing;
        if (Application.Current is { } app)
            TrayIcon.GetIcons(app)?.Remove(_tray);
        _tray.Dispose();
    }
}
