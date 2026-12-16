using System.Collections;
using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.LogicalTree;
using WinProvision.Gui.Shared.Controls.Settings;

namespace WinProvision.Gui.Shared.Search;

/// <summary>Filtros reutilizáveis sobre o que a página mostra, sem mexer nos ViewModels.</summary>
public static class ViewSearch
{
    internal static bool Matches(string text, string query) =>
        query.Length == 0 || text.Contains(query, StringComparison.CurrentCultureIgnoreCase);

    /// <summary>Filtro de uma lista: sem consulta, a lista volta a usar a coleção original.</summary>
    public sealed class Items<T>(ItemsControl list, Func<IEnumerable<T>?> source, Func<T, string> text)
    {
        private INotifyCollectionChanged? _watched;
        private string _query = "";

        public void Apply(string query)
        {
            _query = query;
            var items = source();
            if (items is null)
                return;

            if (_watched is null && items is INotifyCollectionChanged watched)
            {
                _watched = watched;
                watched.CollectionChanged += (_, _) =>
                {
                    if (_query.Length > 0)
                        Apply(_query);
                };
            }

            IEnumerable next = query.Length == 0 ? items : items.Where(item => Matches(text(item), query)).ToList();
            if (!ReferenceEquals(list.ItemsSource, next))
                list.ItemsSource = next;
        }
    }

    /// <summary>
    /// Esconde os filhos de um ou mais painéis cujo texto não contém a consulta. O painel é pedido a cada
    /// aplicação, porque páginas com subpáginas trocam de conteúdo.
    /// </summary>
    public sealed class Panels : PageSearch
    {
        public Panels(string placeholder, Func<IEnumerable<Panel?>> panels) : this(placeholder, panels, new()) { }

        private readonly Action _reapply;

        private Panels(string placeholder, Func<IEnumerable<Panel?>> panels, State state)
            : base(placeholder, query => Filter(panels, state, query)) => _reapply = Reapply;

        /// <summary>Chamado quando a página troca ou reconstrói o conteúdo.</summary>
        public void Refresh() => _reapply();

        private sealed class State
        {
            public List<IDisposable> Hidden { get; } = [];
        }

        private static void Filter(Func<IEnumerable<Panel?>> panels, State state, string query)
        {
            foreach (var hidden in state.Hidden)
                hidden.Dispose();
            state.Hidden.Clear();
            if (query.Length == 0)
                return;

            foreach (var child in panels().OfType<Panel>().SelectMany(panel => panel.Children))
            {
                // Prioridade de animação: ao descartar, voltam os valores e ligações originais.
                if (!Matches(TextOf(child), query)
                    && child.SetValue(Visual.IsVisibleProperty, false, BindingPriority.Animation) is { } undo)
                    state.Hidden.Add(undo);
            }
        }
    }

    /// <summary>Primeiro painel dentro de uma página (atravessa ScrollViewer, UserControl e Border).</summary>
    public static Panel? PanelOf(object? content) => content switch
    {
        Panel panel => panel,
        ContentControl control => PanelOf(control.Content),
        Decorator decorator => PanelOf(decorator.Child),
        _ => null,
    };

    private static string TextOf(Control root)
    {
        var parts = new System.Collections.Generic.List<string?>();
        foreach (var node in root.GetSelfAndLogicalDescendants())
        {
            switch (node)
            {
                case TextBlock block:
                    parts.Add(block.Text);
                    break;
                case SettingsCard card:
                    parts.Add(card.Header as string);
                    parts.Add(card.Description as string);
                    break;
                case ContentControl { Content: string content }:
                    parts.Add(content);
                    break;
            }
        }

        return string.Join(' ', parts);
    }
}
