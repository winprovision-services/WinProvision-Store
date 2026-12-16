using Devolutions.AgentSkills;
using WinProvision.Extensions.AgentSkills;
using WinProvision.Gui.Shared;
using WinProvision.Gui.Shared.Search;
using Avalonia.Controls;

namespace WinProvision.Gui.Features.Extensions.AgentSkills;

public partial class AgentSkillsView : UserControl
{
    private ISearchBoxPage? _search;

    public ISearchBoxPage Search
    {
        get
        {
            if (_search is null)
            {
                AgentSkillsViewModel? Model() => DataContext as AgentSkillsViewModel;
                var skills = new ViewSearch.Items<SkillItem>(SkillList, () => Model()?.Skills,
                    item => $"{item.Name} {item.Description} {item.SourceName}");
                var plugins = new ViewSearch.Items<AgentPluginItem>(PluginList, () => Model()?.Plugins,
                    item => $"{item.Id} {item.Description}");
                var marketplaces = new ViewSearch.Items<AgentPluginMarketplace>(MarketplaceList, () => Model()?.Marketplaces,
                    item => $"{item.Name} {item.Source}");
                _search = new PageSearch("Pesquisar skills e plugins", query =>
                {
                    skills.Apply(query);
                    plugins.Apply(query);
                    marketplaces.Apply(query);
                });
            }

            return _search;
        }
    }

    public AgentSkillsView()
    {
        InitializeComponent();
    }
}
