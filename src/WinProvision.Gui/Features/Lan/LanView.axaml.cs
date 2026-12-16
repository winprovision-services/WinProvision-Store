using WinProvision.Gui.Shared;
using WinProvision.Gui.Shared.Search;
using Avalonia.Controls;

namespace WinProvision.Gui.Features.Lan;

public partial class LanView : UserControl
{
    private ISearchBoxPage? _search;

    public ISearchBoxPage Search
    {
        get
        {
            if (_search is null)
            {
                var filter = new ViewSearch.Items<LanPeerRow>(PeerList,
                    () => (DataContext as LanViewModel)?.Peers, row => row.Summary);
                _search = new PageSearch("Pesquisar computadores na rede", filter.Apply);
            }

            return _search;
        }
    }

    public LanView()
    {
        InitializeComponent();
    }
}
