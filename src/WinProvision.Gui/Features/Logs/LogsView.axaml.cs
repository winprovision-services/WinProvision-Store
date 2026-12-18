using WinProvision.Platform.Localization;
using WinProvision.Gui.Shared;
using WinProvision.Gui.Shared.Search;
using WinProvision.Contracts.Diagnostics;
using Avalonia.Controls;

namespace WinProvision.Gui.Features.Logs;

/// <summary>Tela Logs. O código-behind só inicializa o XAML; leitura e exportação estão no ViewModel.</summary>
public partial class LogsView : UserControl
{
    private ISearchBoxPage? _search;

    public ISearchBoxPage Search
    {
        get
        {
            if (_search is null)
            {
                var filter = new ViewSearch.Items<LogEntry>(LogList,
                    () => (DataContext as LogsViewModel)?.Entries, entry => $"{entry.Source} {entry.Module} {entry.Message}");
                _search = new PageSearch(Localizer.T("Search logs"), filter.Apply);
            }

            return _search;
        }
    }

    public LogsView()
    {
        InitializeComponent();
    }
}
