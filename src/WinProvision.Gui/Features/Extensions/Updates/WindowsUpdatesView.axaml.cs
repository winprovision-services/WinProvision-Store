using WinProvision.Gui.Shared;
using WinProvision.Gui.Shared.Search;
using Avalonia.Controls;

namespace WinProvision.Gui.Features.Extensions.Updates;

public partial class WindowsUpdatesView : UserControl
{
    private ISearchBoxPage? _search;

    public ISearchBoxPage Search
    {
        get
        {
            if (_search is null)
            {
                var filter = new ViewSearch.Items<WindowsUpdateRow>(UpdateList,
                    () => (DataContext as WindowsUpdatesViewModel)?.Rows, row => $"{row.Title} {row.Details}");
                _search = new PageSearch("Pesquisar atualizações", filter.Apply);
            }

            return _search;
        }
    }

    public WindowsUpdatesView()
    {
        InitializeComponent();
    }
}
